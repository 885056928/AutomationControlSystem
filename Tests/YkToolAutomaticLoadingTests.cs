using System.Reflection;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

/// <summary>启动与进入页面只触发连接及读取，不自动下发运动或输出。</summary>
public sealed class YkToolAutomaticLoadingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Startup_AttemptsConnectionOnceAndManualRetryRemainsAvailable(bool fail)
    {
        var session = new YkDiagnosticToolTests.FakeSession { FailConnect = fail };
        var vm = new MainWindowViewModel(session);
        try
        {
            await Initialize(vm);
            await Initialize(vm);
            Assert.Equal(1, session.Connections);
            Assert.Equal(!fail, vm.IsConnected);
            Assert.Equal(0, session.Executions);
            if (fail)
            {
                Assert.Contains("Runtime unavailable", vm.StatusMessage);
                session.FailConnect = false;
                await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                Assert.True(vm.IsConnected);
                Assert.Equal(2, session.Connections);
            }
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task ClosingDuringStartup_WaitsForConnectionAndDoesNotReconnect()
    {
        var session = new YkDiagnosticToolTests.FakeSession { BlockConnect = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            var initialization = vm.InitializeAsync();
            await session.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Same(initialization, vm.InitializeAsync());
            var closing = vm.ShutdownAsync();
            Assert.False(closing.IsCompleted);
            Assert.Equal(0, session.Disposals);
            session.Release.Set();
            await initialization;
            await closing;
            await vm.InitializeAsync();
            Assert.Equal(1, session.Connections);
            Assert.Equal(1, session.Disposals);
            Assert.False(vm.IsConnected);
        }
        finally
        {
            if (session.Disposals == 0) session.Release.Set();
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task EnterAxis_ReadsListAndSnapshotOncePerEntryWithoutMotion()
    {
        var session = new YkAxisMotionToolTests.AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await Initialize(vm);
            await Enter(vm.AxisPage);
            await Enter(vm.AxisPage);
            Assert.Equal(new[] { "2", "7", "21" }, vm.AxisPage.AxisNumbers);
            Assert.Equal("120.250", vm.AxisPage.CurrentPosition);
            Assert.Equal(1, session.Calls.Count(call => call.Key == "Axis.GetAxisList"));
            await vm.AxisPage.SelectAxisCommand.ExecuteAsync("7");
            typeof(AxisViewModel).GetMethod("SetPageActive", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm.AxisPage, [false]);
            await Enter(vm.AxisPage);
            Assert.Equal(2, session.Calls.Count(call => call.Key == "Axis.GetAxisList"));
            Assert.Equal("7", vm.AxisPage.AxisIndex);
            Assert.All(session.Calls, call => Assert.True(call.Key == "Axis.GetAxisList" || call.Key.StartsWith("Axis.Read")));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task EnterIo_ScansOncePerEntryAndMergesWithoutWritesOrDuplicates()
    {
        var session = new YkIoMappingScanTests.MappingSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await Initialize(vm);
            await Enter(vm.IoPage);
            var original = vm.IoPage.InputPoints[0];
            await Enter(vm.IoPage);
            Assert.Equal(9, session.Calls.Count);
            YkIoToolTests.SetActive(vm.IoPage, false);
            await Enter(vm.IoPage);
            Assert.Equal(18, session.Calls.Count);
            Assert.Equal(16, vm.IoPage.InputPoints.Count);
            Assert.Equal(16, vm.IoPage.OutputPoints.Count);
            Assert.Same(original, vm.IoPage.InputPoints[0]);
            Assert.All(session.Calls, key => Assert.Contains("Location", key));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    private static Task Initialize(MainWindowViewModel model) => model.InitializeAsync();
    private static Task Enter(object model) => Invoke(model, "EnterPageAsync");
    private static Task Invoke(object model, string name)
    {
        var method = model.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.NotNull(method);
        return Assert.IsAssignableFrom<Task>(method.Invoke(model, null));
    }
}
