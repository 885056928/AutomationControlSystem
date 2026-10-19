using Hardware.Abstractions;
using Hardware.Controllers;
using Hardware.Diagnostics;
using Hardware.Services;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

public sealed class YkDiagnosticToolTests
{
    [Fact]
    public async Task SystemHome_ConnectsRuntimeInOneStepAndDisconnectsWithSharedLogs()
    {
        var session = new FakeSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            Assert.Equal("系统", vm.Menus[0].Title);
            Assert.True(vm.SystemPage.ConnectLocalCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Assert.True(vm.IsControllerConnected);
            Assert.True(vm.IsConnected);
            Assert.Equal(1, session.Connections);
            Assert.False(vm.SystemPage.ConnectLocalCommand.CanExecute(null));
            Assert.Equal(0, session.Executions);
            Assert.Contains("控制器已连接", vm.LogText);

            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.False(vm.IsControllerConnected);
            Assert.False(vm.IsConnected);
            Assert.True(vm.SystemPage.ConnectLocalCommand.CanExecute(null));
            Assert.Contains("控制器已断开", vm.LogText);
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
            Assert.True(command.CanExecute(null));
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
            Assert.Contains(key, vm.LogText);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task SystemCommands_AreAbsentFromMenuAndSearchWhileHomeResetStillWorks()
    {
        var session = new FakeSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            Assert.Equal(new[] { "Connection", "AxisControl", "Axis", "Io", "Pdo", "Sdo" }, vm.Menus.Select(menu => menu.Id));
            Assert.DoesNotContain(vm.Commands, command => command.Group == "System");
            vm.SearchText = "System";
            Assert.Empty(vm.VisibleCommands);
            vm.SearchText = "GetRuntimeVersion";
            Assert.Empty(vm.VisibleCommands);
            vm.ClearSearchCommand.Execute(null);
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.SystemPage.WarmResetCommand.ExecuteAsync(null);
            await vm.SystemPage.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal("System.SysWarmReset", session.LastKey);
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
        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.ReadAxisActualPosition");
        vm.ParameterJson = "{\"axisIndex\":7}";
        await vm.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal("Axis.ReadAxisActualPosition", session.LastKey); Assert.Equal("12", vm.ResultJson);
        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.PowerOn");
        vm.ParameterJson = "{\"axisIndex\":7}";
        vm.SelectedMenu = vm.Menus.Single(item => item.Id == "Axis");
        await vm.ExecuteCommand.ExecuteAsync(null); Assert.True(vm.IsConfirmationPending);
        Assert.False(vm.SystemPage.ConnectLocalCommand.CanExecute(null));
        Assert.False(vm.SystemPage.DisconnectCommand.CanExecute(null));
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
        Assert.False(vm.IsConnected);
        Assert.Contains("Runtime unavailable", vm.StatusMessage);
        session.FailConnect = false; await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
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
        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.ReadAxisActualPosition");
        var execute = vm.ExecuteCommand.ExecuteAsync(null);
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
            vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.PowerOn");
            await vm.ExecuteCommand.ExecuteAsync(null); vm.CancelCommand.Execute(null);
            Assert.Equal(0, session.Executions); Assert.False(vm.IsConfirmationPending);
            vm.ClearLogsCommand.Execute(null); Assert.Empty(vm.Logs);
            vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.ReadAxisActualPosition");
            await vm.ExecuteCommand.ExecuteAsync(null);
            var expected = vm.LogText;
            await vm.ExportLogsCommand.ExecuteAsync(path);
            Assert.Equal(expected, await System.IO.File.ReadAllTextAsync(path));
            Assert.Equal(2, vm.Logs.Count);
        }
        finally
        {
            await vm.ShutdownAsync();
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
    }

    [Fact]
    public async Task InjectedManager_RoutesConfirmedMoveAndStopOnlyToSelectedController()
    {
        // 真实适配器只提供既有参数元数据，连接和运动全部由模拟控制器承接。
        using var catalog = new YkEthercatHardware();
        var manager = new HardwareManager();
        var selected = new RoutedController("selected", catalog.Commands);
        var other = new RoutedController("other", catalog.Commands);
        manager.RegisterController(selected);
        manager.RegisterController(other);
        var vm = new MainWindowViewModel(new YkDiagnosticSession(manager, "SELECTED"));
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.MoveAbsoluteEx");
            var parameters = vm.ParameterJson;
            await vm.ExecuteCommand.ExecuteAsync(null);
            Assert.True(vm.IsConfirmationPending);
            Assert.Empty(selected.Executions);
            await vm.ConfirmCommand.ExecuteAsync(null);

            Assert.Equal(new[] { ("Axis.MoveAbsoluteEx", parameters) }, selected.Executions);
            Assert.Equal(selected.Result, vm.ResultJson);
            Assert.Contains("返回 " + selected.Result, vm.LogText);
            // 选中控制器只有四根轴，不能使用优易控适配器的静态轴容量放行轴号。
            vm.StopAxisIndex = "4";
            await vm.StopAxisCommand.ExecuteAsync(null);
            Assert.Null(selected.StoppedAxis);
            Assert.Contains("停止轴号超出控制器范围", vm.StatusMessage);
            vm.StopAxisIndex = "3";
            await vm.StopAxisCommand.ExecuteAsync(null);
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
        public bool FailConnect, BlockExecution, FailDispose, FailDisconnect;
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
            return key switch { "Axis.ReadAxisActualPosition" => "12", "Axis.ReadAxisStatusBase" => "{\"power_on\":\"YKE_TRUE\"}", "System.GetSysVersion" => System.Text.Json.JsonSerializer.Serialize(LibraryVersion), "System.GetRuntimeVersion" => System.Text.Json.JsonSerializer.Serialize(RuntimeVersion), "System.GetThreadID" => "42", _ => "{\"position\":12}" };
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
