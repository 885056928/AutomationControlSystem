using Hardware.Diagnostics;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

public sealed class YkDiagnosticToolTests
{
    [Fact]
    public async Task SystemHome_SeparatesConnectionAndChannelAndDisplaysActualQueries()
    {
        var session = new FakeSession(); var vm = new MainWindowViewModel(session);
        Assert.Equal("系统", vm.Menus[0].Title);
        Assert.True(vm.SystemPage.GetLibraryVersionCommand.CanExecute(null));
        Assert.False(vm.SystemPage.OpenRuntimeChannelCommand.CanExecute(null));
        Assert.False(vm.SystemPage.GetRuntimeVersionCommand.CanExecute(null));
        await vm.SystemPage.GetLibraryVersionCommand.ExecuteAsync(null);
        Assert.Equal("V1.5.3.3", vm.SystemPage.LibraryVersion);
        await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
        Assert.True(vm.IsControllerConnected); Assert.False(vm.IsConnected);
        Assert.False(vm.ExecuteCommand.CanExecute(null));
        Assert.True(vm.SystemPage.OpenRuntimeChannelCommand.CanExecute(null));
        Assert.False(vm.SystemPage.ConnectRemoteCommand.CanExecute(null));
        await vm.SystemPage.OpenRuntimeChannelCommand.ExecuteAsync(null);
        await vm.SystemPage.GetRuntimeVersionCommand.ExecuteAsync(null);
        await vm.SystemPage.GetThreadIdCommand.ExecuteAsync(null);
        Assert.Equal("V1.5.3.0", vm.SystemPage.RuntimeVersion); Assert.Equal("42", vm.SystemPage.ThreadId);
        Assert.Equal("System.GetThreadID", session.LastKey);
        Assert.False(vm.SystemPage.OpenRuntimeChannelCommand.CanExecute(null));
        await vm.SystemPage.ReleaseSystemResourcesCommand.ExecuteAsync(null);
        Assert.True(vm.IsControllerConnected); Assert.False(vm.IsConnected);
        Assert.Equal("--", vm.SystemPage.RuntimeVersion); Assert.Equal("--", vm.SystemPage.ThreadId);
        Assert.Contains("系统资源已释放", vm.ResultJson);
        Assert.False(vm.SystemPage.ReleaseSystemResourcesCommand.CanExecute(null));
        await vm.SystemPage.OpenRuntimeChannelCommand.ExecuteAsync(null);
        await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
        Assert.False(vm.IsControllerConnected); Assert.False(vm.IsConnected);
        Assert.True(vm.SystemPage.ConnectLocalCommand.CanExecute(null));
        await vm.ShutdownAsync();
    }

    [Theory]
    [InlineData(1533u, "V1.5.3.3")]
    [InlineData(1530u, "V1.5.3.0")]
    [InlineData(1000u, "V1.0.0.0")]
    [InlineData(1602u, "V1.6.0.2")]
    [InlineData(0u, "V0.0.0.0")]
    public async Task LibraryVersion_FormatsDecimalComponentsAndPreservesRawResult(uint value, string expected)
    {
        var raw = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var vm = new MainWindowViewModel(new FakeSession { LibraryVersion = raw });
        try
        {
            await vm.SystemPage.GetLibraryVersionCommand.ExecuteAsync(null);
            Assert.Equal(expected, vm.SystemPage.LibraryVersion);
            Assert.Equal(raw, vm.ResultJson);
            Assert.Contains("返回 " + raw, vm.LogText);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task FailedShutdown_CanBeRetriedAfterStoppingProblemIsResolved()
    {
        var session = new FakeSession { FailDispose = true }; var vm = new MainWindowViewModel(session);
        await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
        await vm.SystemPage.OpenRuntimeChannelCommand.ExecuteAsync(null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => vm.ShutdownAsync());
        Assert.False(vm.IsClosing); Assert.True(vm.IsConnected);
        session.FailDispose = false; await vm.ShutdownAsync();
        Assert.Equal(2, session.Disposals); Assert.False(vm.IsConnected);
    }

    [Fact]
    public async Task ReadAndWrite_RequireConnectionAndWriteUsesCapturedConfirmation()
    {
        var session = new FakeSession(); var vm = new MainWindowViewModel(session);
        Assert.False(vm.IsConnected); Assert.False(vm.ExecuteCommand.CanExecute(null));
        await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
        await vm.SystemPage.OpenRuntimeChannelCommand.ExecuteAsync(null);
        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.ReadAxisActualPosition");
        vm.ParameterJson = "{\"axisIndex\":7}";
        await vm.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal("Axis.ReadAxisActualPosition", session.LastKey); Assert.Equal("{\"position\":12}", vm.ResultJson);
        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.PowerOn");
        vm.ParameterJson = "{\"axisIndex\":7}";
        vm.SelectedMenu = vm.Menus.Single(item => item.Id == "Axis");
        await vm.ExecuteCommand.ExecuteAsync(null); Assert.True(vm.IsConfirmationPending);
        Assert.False(vm.SystemPage.GetLibraryVersionCommand.CanExecute(null));
        vm.SelectedMenu = vm.Menus[0]; Assert.Equal("Axis", vm.SelectedMenu.Id);
        Assert.Equal(1, session.Executions);
        vm.ParameterJson = "{\"axisIndex\":8}"; // 即使调用方修改属性，也不能改变待确认目标。
        await vm.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal("{\"axisIndex\":7}", session.LastJson); Assert.False(vm.IsConfirmationPending);
        await vm.ShutdownAsync(); Assert.Equal(1, session.Disposals);
    }

    [Fact]
    public async Task FailureAndInvalidParameters_AreVisibleAndSearchIsGlobal()
    {
        var session = new FakeSession { FailConnect = true }; var vm = new MainWindowViewModel(session);
        await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
        await vm.SystemPage.OpenRuntimeChannelCommand.ExecuteAsync(null); Assert.False(vm.IsConnected);
        Assert.Contains("Runtime unavailable", vm.StatusMessage);
        session.FailConnect = false; await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
        await vm.SystemPage.OpenRuntimeChannelCommand.ExecuteAsync(null);
        vm.SearchText = "ReadStatus";
        Assert.Contains(vm.VisibleCommands, command => command.Group == "Sdo");
        vm.ClearSearchCommand.Execute(null);
        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.ReadAxisActualPosition");
        vm.ParameterJson = "{\"typo\":0}"; await vm.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(0, session.Executions); Assert.Contains("未知字段", vm.StatusMessage);
        await vm.ShutdownAsync();
    }

    [Fact]
    public async Task Shutdown_WaitsForActiveSdkCallBeforeDisposal()
    {
        var session = new FakeSession { BlockExecution = true }; var vm = new MainWindowViewModel(session);
        await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
        await vm.SystemPage.OpenRuntimeChannelCommand.ExecuteAsync(null);
        var execute = vm.SystemPage.GetRuntimeVersionCommand.ExecuteAsync(null);
        await session.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var menu = vm.SelectedMenu;
        vm.SelectedMenu = vm.Menus.Single(item => item.Id == "Io");
        Assert.Same(menu, vm.SelectedMenu); Assert.True(vm.StopAxisCommand.CanExecute(null));
        var closing = vm.ShutdownAsync(); Assert.False(closing.IsCompleted); Assert.Equal(0, session.Disposals);
        session.Release.Set(); await execute; await closing;
        Assert.Equal(1, session.Disposals);
    }

    [Fact]
    public async Task Logs_ExportOnlyCurrentSnapshotAndCancelNeverExecutes()
    {
        var session = new FakeSession(); var vm = new MainWindowViewModel(session);
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "yk-tool-log-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.SystemPage.OpenRuntimeChannelCommand.ExecuteAsync(null);
            vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.PowerOn");
            await vm.ExecuteCommand.ExecuteAsync(null); vm.CancelCommand.Execute(null);
            Assert.Equal(0, session.Executions); Assert.False(vm.IsConfirmationPending);
            vm.ClearLogsCommand.Execute(null); Assert.Empty(vm.Logs);
            vm.SelectedCommand = vm.Commands.Single(command => command.Key == "System.GetRuntimeVersion");
            await vm.ExecuteCommand.ExecuteAsync(null);
            var expected = vm.LogText;
            await vm.ExportLogsCommand.ExecuteAsync(path);
            Assert.Equal(expected, await System.IO.File.ReadAllTextAsync(path));
            Assert.Equal(2, vm.Logs.Count);
        }
        finally { await vm.ShutdownAsync(); if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
    }

    internal sealed class FakeSession : YkDiagnosticSession
    {
        private bool _connected, _controllerConnected;
        public bool FailConnect, BlockExecution, FailDispose;
        public int Executions, Disposals;
        public string LastKey = "", LastJson = "";
        public string LibraryVersion = "1533", RuntimeVersion = "1530";
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new(false);
        public override bool IsConnected => _connected;
        public override void ConnectLocal() { if (FailConnect) throw new InvalidOperationException("Runtime unavailable"); _connected = true; }
        public override bool IsControllerConnected => _controllerConnected;
        public override void AttachLocalController() { if (FailConnect) throw new InvalidOperationException("Runtime unavailable"); _controllerConnected = true; }
        public override void ConnectController(string address, uint port) => AttachLocalController();
        public override void OpenRuntimeChannel() { if (!_controllerConnected) throw new InvalidOperationException("Controller unavailable"); _connected = true; }
        public override void CloseRuntimeChannel() => _connected = false;
        public override void Disconnect() { _connected = false; _controllerConnected = false; }
        public override string Execute(string key, string json)
        {
            Executions++; LastKey = key; LastJson = json; Entered.TrySetResult();
            if (BlockExecution && !Release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Test release missing");
            return key switch { "System.GetSysVersion" => LibraryVersion, "System.GetRuntimeVersion" => RuntimeVersion, "System.GetThreadID" => "42", _ => "{\"position\":12}" };
        }
        public override void Dispose() { Disposals++; if (FailDispose) throw new InvalidOperationException("Stop not confirmed"); _connected = false; _controllerConnected = false; Release.Dispose(); }
    }
}
