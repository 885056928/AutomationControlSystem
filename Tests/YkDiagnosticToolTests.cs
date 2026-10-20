using Hardware.Abstractions;
using Hardware.Controllers;
using Hardware.Diagnostics;
using Hardware.Services;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

public sealed class YkDiagnosticToolTests
{
    [Fact]
    public async Task SystemHome_ConnectsRuntimeInOneStepAndDisplaysOperationResults()
    {
        var session = new FakeSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            Assert.Equal("系统", vm.Menus[0].Title);
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Assert.True(vm.IsControllerConnected);
            Assert.True(vm.IsConnected);
            Assert.Equal(1, session.Connections);
            Assert.False(vm.SystemPage.ConnectLocalCommand.CanExecute(null));
            Assert.Equal(0, session.Executions);
            Assert.Contains("控制器已连接", vm.StatusMessage);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.False(vm.IsConnected);
            Assert.True(vm.SystemPage.ConnectLocalCommand.CanExecute(null));
            Assert.Contains("控制器已断开", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task SystemHome_FailedDisconnectKeepsConnectionAndAllowsRetry()
    {
        var session = new FakeSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            session.FailDisconnect = true;
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.True(vm.IsConnected);
            Assert.Contains("Disconnect failed", vm.StatusMessage);
            Assert.False(vm.SystemPage.ConnectLocalCommand.CanExecute(null));
            Assert.True(vm.SystemPage.DisconnectCommand.CanExecute(null));
            session.FailDisconnect = false;
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.False(vm.IsConnected);
            Assert.True(vm.SystemPage.ConnectLocalCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("System.SysColdReset", "{\"delay\":1000}")]
    [InlineData("System.SysWarmReset", "{\"master\":\"YKE_ECAT_A\"}")]
    public async Task SystemReset_RequiresConnectionAndConfirmationAndCanBeCancelled(string key, string json)
    {
        var session = new FakeSession();
        var vm = new MainWindowViewModel(session);
        var command = key == "System.SysColdReset" ? vm.SystemPage.ColdResetCommand : vm.SystemPage.WarmResetCommand;
        try
        {
            Assert.False(command.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await command.ExecuteAsync(null);
            Assert.True(vm.IsConfirmationPending);
            Assert.Equal(0, session.Executions);
            Assert.Contains(key, vm.PendingSummary);
            Assert.False(command.CanExecute(null));
            vm.CancelCommand.Execute(null);
            Assert.Equal(0, session.Executions);
            await command.ExecuteAsync(null);
            await vm.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal(key, session.LastKey);
            Assert.Equal(json, session.LastJson);
            Assert.Equal(1, session.Executions);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(true, "冷复位")]
    [InlineData(false, "热复位")]
    public async Task Reset_ExecutionStatusShowsOperationNameWithoutSdkArguments(bool cold, string title)
    {
        var session = new FakeSession { BlockExecution = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var reset = cold ? vm.SystemPage.ColdResetCommand : vm.SystemPage.WarmResetCommand;
            await reset.ExecuteAsync(null);
            Assert.Equal("是否执行" + title + "？", vm.SystemPage.ResetConfirmationMessage);
            var execution = vm.ConfirmCommand.ExecuteAsync(null);
            await session.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal("正在执行：" + title, vm.StatusMessage);
            Assert.Equal(1, session.Executions);
            session.Release.Set();
            await execution;
        }
        finally
        {
            session.Release.Set();
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Menus_OnlyContainDedicatedSystemAxisAndIoPages()
    {
        var vm = new MainWindowViewModel(new FakeSession());
        try
        {
            Assert.Equal(new[] { "Connection", "AxisControl", "IoControl", "PdoSdoControl" }, vm.Menus.Select(menu => menu.Id));
            Assert.Null(typeof(MainWindowViewModel).GetProperty("LogText"));
            Assert.Null(typeof(MainWindowViewModel).GetProperty("SearchText"));
            Assert.Null(typeof(MainWindowViewModel).GetProperty("ParameterJson"));
            Assert.Null(typeof(MainWindowViewModel).GetProperty("ExportLogsCommand"));
            var page = vm.Menus.Single(menu => menu.Id == "AxisControl");
            vm.SelectedMenu = page;
            Assert.Same(page, vm.CurrentPage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task FailedShutdown_CanBeRetriedAfterStoppingProblemIsResolved()
    {
        var session = new FakeSession { FailDispose = true };
        var vm = new MainWindowViewModel(session);
        await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => vm.ShutdownAsync());
        Assert.False(vm.IsClosing);
        Assert.True(vm.IsConnected);
        session.FailDispose = false;
        await vm.ShutdownAsync();
        Assert.Equal(2, session.Disposals);
        Assert.False(vm.IsConnected);
    }

    [Fact]
    public async Task ConnectionFailure_IsVisibleAndCanBeRetried()
    {
        var session = new FakeSession { FailConnect = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Assert.False(vm.IsConnected);
            Assert.Contains("Runtime unavailable", vm.StatusMessage);
            session.FailConnect = false;
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Assert.True(vm.IsConnected);
            Assert.Contains("控制器已连接", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Shutdown_WaitsForActiveSdkCallBeforeDisposal()
    {
        var session = new FakeSession { BlockExecution = true };
        var vm = new MainWindowViewModel(session);
        await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
        vm.AxisPage.AxisIndex = "0";
        var execute = vm.AxisPage.ReadPositionCommand.ExecuteAsync(null);
        try
        {
            await session.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            var menu = vm.SelectedMenu;
            vm.SelectedMenu = vm.Menus.Single(item => item.Id == "AxisControl");
            Assert.Same(menu, vm.SelectedMenu);
            Assert.True(vm.AxisPage.StopCommand.CanExecute(null));
            var closing = vm.ShutdownAsync();
            Assert.False(closing.IsCompleted);
            Assert.Equal(0, session.Disposals);
            session.Release.Set();
            await execute;
            await closing;
            Assert.Equal(1, session.Disposals);
        }
        finally
        {
            // 在断言失败时也释放模拟 SDK 等待，避免测试遗留后台调用。
            if (session.Disposals == 0)
            {
                session.Release.Set();
                await execute;
                await vm.ShutdownAsync();
            }
        }
    }

    [Fact]
    public async Task InjectedManager_RoutesDirectAxisControlAndStopOnlyToSelectedController()
    {
        using var catalog = new YkEthercatHardware();
        var manager = new HardwareManager();
        var selected = new RoutedController("selected", catalog.Commands);
        var other = new RoutedController("other", catalog.Commands);
        manager.RegisterController(selected);
        manager.RegisterController(other);
        var session = new YkDiagnosticSession(manager, "SELECTED");
        Assert.Equal(8u, session.DigitalInputBitCapacity);
        Assert.Equal(16u, session.DigitalOutputBitCapacity);
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            vm.AxisPage.AxisIndex = "3";
            await vm.AxisPage.PowerOnCommand.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            Assert.Equal(new[] { ("Axis.PowerOn", "{\"axisIndex\":3}") }, selected.Executions);
            Assert.Equal(selected.Result, vm.StatusMessage);
            vm.AxisPage.AxisIndex = "4";
            Assert.False(vm.AxisPage.StopCommand.CanExecute(null));
            await vm.AxisPage.StopCommand.ExecuteAsync(null);
            Assert.Null(selected.StoppedAxis);
            vm.AxisPage.AxisIndex = "3";
            await vm.AxisPage.StopCommand.ExecuteAsync(null);
            Assert.Equal(3u, selected.StoppedAxis);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
        Assert.Equal(0, other.Calls);
        Assert.Empty(other.Executions);
        Assert.Same(other, manager.GetController("other"));
        Assert.Null(manager.GetController("selected"));
    }

    internal sealed class FakeSession : YkDiagnosticSession
    {
        private bool _connected, _controllerConnected;
        public bool FailConnect, BlockConnect, BlockExecution, FailDispose, FailDisconnect;
        public int Executions, Disposals, Connections;
        public uint? LastStoppedAxis;
        public string LastKey = "", LastJson = "";
        public string LibraryVersion = "V1.5.3.3", RuntimeVersion = "V1.5.3.0";
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new(false);
        public override bool IsConnected => _connected;
        public override void ConnectLocal()
        {
            Connections++;
            if (BlockConnect)
            {
                Entered.TrySetResult();
                if (!Release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Test connection release missing");
            }
            if (FailConnect) throw new InvalidOperationException("Runtime unavailable");
            _connected = _controllerConnected = true;
        }
        public override bool IsControllerConnected => _controllerConnected;
        public override void AttachLocalController() { if (FailConnect) throw new InvalidOperationException("Runtime unavailable"); _controllerConnected = true; }
        public override void OpenRuntimeChannel() { if (!_controllerConnected) throw new InvalidOperationException("Controller unavailable"); _connected = true; }
        public override void CloseRuntimeChannel() => _connected = false;
        public override void Disconnect()
        {
            if (FailDisconnect) throw new InvalidOperationException("Disconnect failed");
            _connected = _controllerConnected = false;
        }
        public override string Execute(string key, string json)
        {
            Executions++; LastKey = key; LastJson = json; Entered.TrySetResult();
            if (BlockExecution && !Release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Test release missing");
            return key switch { "Axis.GetAxisList" => "[0,7]", "Axis.ReadAxisCommandPosition" => "12", "Axis.ReadAxisActualPosition" => "12", "Axis.ReadAxisStatusBase" => "{\"power_on\":\"YKE_TRUE\"}", "System.GetSysVersion" => System.Text.Json.JsonSerializer.Serialize(LibraryVersion), "System.GetRuntimeVersion" => System.Text.Json.JsonSerializer.Serialize(RuntimeVersion), "System.GetThreadID" => "42", _ => "{\"position\":12}" };
        }
        public override void StopAxis(uint axisIndex) => LastStoppedAxis = axisIndex;
        public override void Dispose() { Disposals++; if (FailDispose) throw new InvalidOperationException("Stop not confirmed"); _connected = false; _controllerConnected = false; Release.Dispose(); }
    }

    private sealed class RoutedController(string controllerId, IReadOnlyList<YkDiagnosticCommand> commands) : IHardwareController
    {
        public string ControllerId => controllerId;
        public bool IsConnected { get; private set; }
        public bool IsControllerConnected { get; private set; }
        public uint AxisCapacity => 4;
        public uint DigitalInputBitCapacity => 8;
        public uint DigitalOutputBitCapacity => 16;
        public IReadOnlyList<YkDiagnosticCommand> Commands => commands;
        public int Calls { get; private set; }
        public uint? StoppedAxis { get; private set; }
        public List<(string Key, string Json)> Executions { get; } = [];
        public string Result => "{\"accepted\":true}";

        public void AttachLocalController() { Calls++; IsControllerConnected = true; }
        public void OpenRuntimeChannel() { Calls++; IsConnected = true; }
        public void CloseRuntimeChannel() { Calls++; IsConnected = false; }
        public void ConnectLocal() { Calls++; IsControllerConnected = IsConnected = true; }
        public void Disconnect() { Calls++; IsControllerConnected = IsConnected = false; }
        public void StopAxis(uint axisIndex) { Calls++; StoppedAxis = axisIndex; }
        public string ExecuteCommand(string key, string json)
        {
            Calls++;
            Executions.Add((key, json));
            return Result;
        }
        public void Dispose() { Calls++; IsControllerConnected = IsConnected = false; }
    }
}
