using BasicConfig.Services;
using Hardware.Controllers;
using Hardware.Models;
using Motion.Models;
using Motion.Services;
using Pages.Models;
using Pages.ViewModels;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

/// <summary>所有硬件调用使用替身，验证参数路由、实际回读、停止及资源顺序，不访问 Runtime。</summary>
public sealed class AxisManualMotionTests
{
    [Fact]
    public void Telemetry_SeparatesCommandActualAndDriveAlarm_AndDoesNotInventMissingValues()
    {
        var row = new ConfiguredAxis
        {
            Configuration = new() { AxisName = "X" }, IsStateConfirmed = true,
            Runtime = new() { AxisId = "X", Position = 1.23456m, CommandPosition = 8.76543m, DriveAlarmCode = 0, DriveAlarmActive = true }
        };
        Assert.Equal(8.76543m, row.CommandPosition);
        Assert.True(row.DriveAlarm);
        Assert.True(row.HasAlarm);
        Assert.Contains("1.235", row.ActualPositionText);
        var unsupported = row with { Runtime = new() { AxisId = "X", Position = 10 } };
        Assert.Null(unsupported.CommandPosition);
        Assert.Null(unsupported.DriveAlarm);
        Assert.NotEqual(unsupported.PositionText, unsupported.CommandPositionText);
        var stale = row with { IsStateConfirmed = false };
        Assert.Null(stale.CommandPosition);
        Assert.Null(stale.DriveAlarm);
    }

    [Fact]
    public async Task ConfiguredController_RoutesNewCommandsAndLegacyDriverRejectsUnsupportedParameters()
    {
        var first = new ManualHardware();
        var second = new ManualHardware();
        var configured = new ConfiguredMotionController(() =>
        [
            new("A", new YkEthercatMotionController(new Dictionary<string, uint> { ["First"] = 0 }, [], first), ["First"], []),
            new("B", new YkEthercatMotionController(new Dictionary<string, uint> { ["Second"] = 1 }, [], second), ["Second"], [])
        ]);
        await using var manager = new MotionControlManager(configured, new RuntimeDataStore());
        await manager.ConnectAsync();
        Assert.True((await manager.ExecuteAxisMotionAsync(new("Second", AxisManualMotionMode.Absolute, 12, Motion: new() { Velocity = 4 }))).Success);
        Assert.Equal(0, first.Moves);
        Assert.Equal(1, second.Moves);
        Assert.Equal(1u, second.LastAxis);
        Assert.True((await manager.ClearAxisAlarmAsync("Second")).Success);
        Assert.Equal(0, first.Clears);
        Assert.Equal(1, second.Clears);
        await using var legacy = new MotionControlManager(new ConfiguredMotionControllerTests.RecordingController("Legacy"), new RuntimeDataStore());
        await legacy.ConnectAsync();
        Assert.False((await legacy.ExecuteAxisMotionAsync(new("X", AxisManualMotionMode.Absolute, Motion: new() { Acceleration = 300 }))).Success);
        Assert.False((await legacy.ClearAxisAlarmAsync("X")).Success);
    }

    [Fact]
    public async Task StopFailure_RemainsVisibleAndDoesNotAllowAnotherJog()
    {
        using var files = new AxisControlConfigFixture();
        var hardware = new ManualHardware();
        var session = CreateSession(hardware);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            await vm.ConnectCommand.ExecuteAsync(null);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
            vm.StartJogCommand.Execute("Positive");
            await ModuleTestingTests.Until(() => hardware.Jogs > 0);
            hardware.FailStop = true;
            vm.StopJogCommand.Execute(null);
            await vm.ManualMotionTask.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Contains("stop failed", vm.LogText);
            Assert.False(session.IsStateConfirmed);
            Assert.False(vm.CanJog);
        }
        finally
        {
            hardware.FailStop = false;
            await session.ShutdownAsync();
        }
    }

    [Fact]
    public async Task SilentReadback_DoesNotToggleBusyOrReplaceDraftsAndStatus()
    {
        using var files = new AxisControlConfigFixture();
        var hardware = new ManualHardware();
        var session = CreateSession(hardware);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            await vm.ConnectCommand.ExecuteAsync(null);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
            var draft = vm.RelativeMotion.Parameters.Single(field => field.Key == "Velocity");
            draft.Value = "123";
            var status = session.StatusMessage;
            var busy = new List<bool>();
            session.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(session.IsBusy)) busy.Add(session.IsBusy); };
            await session.RefreshReadbackAsync("AxisControl");
            Assert.DoesNotContain(true, busy);
            Assert.Equal(status, session.StatusMessage);
            Assert.Same(draft, vm.RelativeMotion.Parameters.Single(field => field.Key == "Velocity"));
            Assert.Equal("123", draft.Value);
        }
        finally
        {
            await session.ShutdownAsync();
        }
    }

    [Fact]
    public async Task FullProfileAndHomeParameters_ArriveAtHardwareWithoutWritingConfiguration()
    {
        using var files = new AxisControlConfigFixture();
        var hardware = new ManualHardware();
        var session = CreateSession(hardware);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            await vm.ConnectCommand.ExecuteAsync(null);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
            var speedPath = new AxisSpeedConfigService(files.Directory).GetConfigPath("X");
            var original = System.IO.File.ReadAllBytes(speedPath);
            Set(vm.AbsoluteMotion, "Velocity", "12");
            Set(vm.AbsoluteMotion, "StartVelocity", "2");
            Set(vm.AbsoluteMotion, "StopVelocity", "3");
            Set(vm.AbsoluteMotion, "Acceleration", "456");
            Set(vm.AbsoluteMotion, "Deceleration", "567");
            Set(vm.AbsoluteMotion, "AccelerationJerk", "678");
            Set(vm.AbsoluteMotion, "DecelerationJerk", "789");
            vm.TargetPosition = "17.5";
            await vm.MoveAbsoluteCommand.ExecuteAsync(null);
            Assert.Equal(0u, hardware.LastAxis);
            Assert.Equal(17.5m, hardware.LastTarget);
            Assert.Equal(new AxisMotionParameters { Velocity = 12, StartVelocity = 2, StopVelocity = 3, Acceleration = 456, Deceleration = 567, AccelerationJerk = 678, DecelerationJerk = 789 }, hardware.LastProfile);
            Assert.Equal(7m, vm.RelativeMotion.Number("Velocity"));
            Set(vm.HomeMotion, "Mode", "35");
            Set(vm.HomeMotion, "SearchVelocity", "4");
            Set(vm.HomeMotion, "CrawlVelocity", "1");
            Set(vm.HomeMotion, "Acceleration", "200");
            Set(vm.HomeMotion, "Jerk", "300");
            Set(vm.HomeMotion, "Offset", "-2");
            vm.HomeMotion.Parameters.Single(field => field.Key == "ClearPositionAfterHome").BooleanValue = true;
            await vm.HomeCommand.ExecuteAsync(null);
            Assert.Equal(new AxisHomeParameters { Mode = 35, SearchVelocity = 4, CrawlVelocity = 1, Acceleration = 200, Jerk = 300, Offset = -2, ClearPositionAfterHome = true }, hardware.LastHome);
            Assert.Equal(original, System.IO.File.ReadAllBytes(speedPath));
            Set(vm.AbsoluteMotion, "Velocity", "-1");
            var sent = hardware.Moves;
            await vm.MoveAbsoluteCommand.ExecuteAsync(null);
            Assert.Equal(sent, hardware.Moves);
            Assert.NotEmpty(vm.LogFeedback);
        }
        finally
        {
            await session.ShutdownAsync();
        }
    }

    [Fact]
    public async Task DriveWarningWithoutCode_IsShownAndClearAlarmUsesCorrectAxis()
    {
        using var files = new AxisControlConfigFixture();
        var hardware = new ManualHardware { Warning = 2 };
        var session = CreateSession(hardware);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            await vm.ConnectCommand.ExecuteAsync(null);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
            Assert.True(vm.SelectedConfiguredAxis!.DriveAlarm);
            Assert.False(vm.HomeCommand.CanExecute(null));
            await vm.ClearAlarmCommand.ExecuteAsync(null);
            Assert.Equal(0u, hardware.LastAxis);
            Assert.Equal(1, hardware.Clears);
            Assert.False(vm.SelectedConfiguredAxis!.DriveAlarm);
            Assert.Contains(Language.Services.LanguageManager.GetString("Motion_ClearAxisAlarm"), vm.LogText);
        }
        finally
        {
            await session.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Jog_ReleaseOrPageLeaveStopsOwnedAxisAndKeepsOtherAxisUntouched(bool leave)
    {
        using var files = new AxisControlConfigFixture();
        var hardware = new ManualHardware();
        var session = CreateSession(hardware);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            await vm.ConnectCommand.ExecuteAsync(null);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
            Set(vm.JogMotion, "Velocity", "6");
            vm.StartJogCommand.Execute("Negative");
            await ModuleTestingTests.Until(() => hardware.Jogs == 1);
            Assert.True(vm.IsManualRunActive);
            Assert.False(vm.CanSelectAxis);
            Assert.True(vm.CanJog); // 自身保持可按压，不能因回读或忙碌丢失捕获。
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "Y");
            Assert.Equal("X", vm.SelectedConfiguredAxis!.AxisName);
            await ModuleTestingTests.Until(() => vm.SelectedConfiguredAxis!.IsMoving == true);
            Assert.True(hardware.Negative);
            Assert.Equal(6m, hardware.LastProfile!.Velocity);
            if (leave) vm.IsActive = false;
            else vm.StopJogCommand.Execute(null);
            await vm.ManualMotionTask.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(new[] { 0u }, hardware.Stops);
            Assert.False(vm.IsManualRunActive);
            Assert.False(vm.SelectedConfiguredAxis!.IsMoving);
            Assert.False(session.IsBusy);
        }
        finally
        {
            await session.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reciprocation_WaitsForRealArrivalAndStopsOnTimeoutOrCancellation(bool cancel)
    {
        using var files = new AxisControlConfigFixture();
        var hardware = new ManualHardware { NeverArrive = true };
        var session = CreateSession(hardware);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            await vm.ConnectCommand.ExecuteAsync(null);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
            vm.SegmentTimeout = "0.3";
            vm.ReciprocatingStart = "5";
            var task = vm.ReciprocateCommand.ExecuteAsync(null);
            await ModuleTestingTests.Until(() => hardware.Moves > 0);
            Assert.True(vm.StopCommand.CanExecute(null));
            if (cancel) await vm.StopCommand.ExecuteAsync(null);
            await task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1, hardware.Moves); // 未到位或停止后不能发下一段。
            Assert.Equal(new[] { 0u }, hardware.Stops);
            Assert.False(vm.IsManualRunActive);
            if (!cancel) Assert.Contains("超时", vm.LogText + vm.LogFeedback);
        }
        finally
        {
            await session.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Reciprocation_CompletesRequestedCyclesAndShutdownCancelsJogBeforeDisposal()
    {
        using var files = new AxisControlConfigFixture();
        var hardware = new ManualHardware();
        var session = CreateSession(hardware);
        using var vm = new AxisControlViewModel(session, files.Service);
        await vm.ConnectCommand.ExecuteAsync(null);
        vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
        vm.ReciprocatingStart = "2";
        vm.ReciprocatingEnd = "8";
        vm.ReciprocatingCycles = "2";
        await vm.ReciprocateCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(new[] { 2m, 8m, 2m, 8m, 2m }, hardware.Targets);
        Assert.False(vm.IsManualRunActive);
        vm.StartJogCommand.Execute("Positive");
        await ModuleTestingTests.Until(() => hardware.Jogs > 0);
        await session.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(3));
        await vm.ManualMotionTask;
        Assert.True(hardware.StoppedBeforeDispose);
    }

    private static void Set(AxisMotionTabViewModel tab, string key, string value) => tab.Parameters.Single(field => field.Key == key).Value = value;
    private static MotionControlSessionViewModel CreateSession(ManualHardware hardware)
    {
        var users = new FakeUserService();
        users.Authenticate("engineer", "123456");
        var controller = new YkEthercatMotionController(new Dictionary<string, uint> { ["X"] = 0, ["Y"] = 1 }, [], hardware);
        return new MotionControlSessionViewModel(new MotionControlManager(controller, new RuntimeDataStore()), users, null);
    }

    internal sealed class ManualHardware : YkEthercatHardware
    {
        private bool _connected, _moving;
        private decimal _position;
        public bool NeverArrive;
        public bool FailStop;
        public uint Warning, LastAxis;
        public int Moves, Jogs, Clears;
        public bool Negative, StoppedBeforeDispose;
        public decimal LastTarget;
        public AxisMotionParameters? LastProfile;
        public AxisHomeParameters? LastHome;
        public List<uint> Stops { get; } = [];
        public List<decimal> Targets { get; } = [];
        public override bool IsConnected => _connected;
        public override void ConnectLocal() => _connected = true;
        public override void Disconnect() => _connected = false;
        public override YkAxisReadback ReadAxis(uint number) => new(true, true, number == 0 && _moving, number == 0 ? _position : 50, 0, Warning, 0, 0, false, false, false, true, 0, 0)
        { CommandPosition = number == 0 ? LastTarget : 50, Done = !_moving };
        public override void ClearAxisAlarm(uint number) { LastAxis = number; Warning = 0; Clears++; }
        public override void Home(uint number, AxisHomeParameters parameters) { LastAxis = number; LastHome = parameters; }
        public override void MoveAbsolute(uint number, decimal position, AxisMotionParameters parameters)
        {
            LastAxis = number; LastTarget = position; LastProfile = parameters; Targets.Add(position); Moves++;
            _moving = NeverArrive;
            if (!NeverArrive) _position = position;
        }
        public override void MoveRelative(uint number, decimal distance, AxisMotionParameters parameters) => MoveAbsolute(number, _position + distance, parameters);
        public override void MoveVelocity(uint number, bool negative, AxisMotionParameters parameters)
        { LastAxis = number; LastProfile = parameters; Negative = negative; _moving = true; Jogs++; }
        public override void Stop(uint number, bool emergency) { Stops.Add(number); if (FailStop) throw new InvalidOperationException("stop failed"); _moving = false; }
        public override void Dispose() { StoppedBeforeDispose = !_moving && Stops.Count > 0; _connected = false; }
    }
}
