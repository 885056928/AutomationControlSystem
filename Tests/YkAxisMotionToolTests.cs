using System.Text.Json;
using Hardware.Diagnostics;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

/// <summary>通过模拟硬件会话验证轴列表和运动请求，不加载厂商 DLL 或连接真实设备。</summary>
public sealed class YkAxisMotionToolTests
{
    [Fact]
    public async Task AxisDiscovery_UsesReturnedSparseNumbersAndClearsOnFailureOrDisconnect()
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.AxisPage;
            Assert.Empty(page.AxisNumbers);
            Assert.False(page.ReadAllAxesCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.Equal(new[] { "2", "7", "21" }, page.AxisNumbers);
            Assert.Equal("2", page.AxisIndex);
            Assert.Contains("3", page.AxisListMessage);
            page.AxisIndex = "7";
            page.RelativeDistance = "-2.5";
            await page.MoveRelativeCommand.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            Assert.Equal(5, session.Calls.Count);
            page.AxisIndex = "21";
            page.RelativeDistance = "9";
            Assert.Equal("21", page.AxisIndex);
            Assert.Equal("9", page.RelativeDistance);
            Assert.Equal("Axis.MoveRelativeEx", session.Calls.Last().Key);
            using var request = JsonDocument.Parse(session.Calls.Last().Json);
            Assert.Equal(7u, request.RootElement.GetProperty("axisIndex").GetUInt32());
            Assert.Equal(-2.5, request.RootElement.GetProperty("config").GetProperty("distance").GetDouble());
            session.AxisList = "[]";
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.Empty(page.AxisNumbers);
            Assert.Equal("", page.AxisIndex);
            Assert.False(page.HomeCommand.CanExecute(null));
            Assert.Contains("未配置", page.AxisListMessage);
            session.AxisList = "[2,7]";
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            session.FailRead = true;
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.Empty(page.AxisNumbers);
            Assert.False(page.MoveAbsoluteCommand.CanExecute(null));
            Assert.Contains("read failed", vm.StatusMessage);
            session.FailRead = false;
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.Empty(page.AxisNumbers);
            Assert.False(page.ReadAllAxesCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Assert.False(page.MoveRelativeCommand.CanExecute(null));
            Assert.False(page.HomeCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e999")]
    [InlineData("abc")]
    [InlineData("")]
    public async Task Motion_InvalidNumbersNeverReachHardware(string invalid)
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            page.AxisIndex = "7";
            Assert.True(page.MoveVelocityCommand.CanExecute(null));
            page.RelativeDistance = invalid;
            page.AbsolutePosition = invalid;
            page.Velocity = invalid;
            Assert.False(page.MoveRelativeCommand.CanExecute(null));
            Assert.False(page.MoveAbsoluteCommand.CanExecute(null));
            Assert.False(page.MoveVelocityCommand.CanExecute(null));
            await page.MoveRelativeCommand.ExecuteAsync(null);
            await page.MoveAbsoluteCommand.ExecuteAsync(null);
            await page.MoveVelocityCommand.ExecuteAsync(null);
            Assert.Empty(session.Calls);
            Assert.False(vm.IsConfirmationPending);
            page.Velocity = "0";
            Assert.False(page.MoveVelocityCommand.CanExecute(null));
            page.Velocity = "-1";
            Assert.False(page.MoveVelocityCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task HomeAndMoves_ValidateCatalogAndExecuteDirectly()
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            page.AxisIndex = "7";
            await page.HomeCommand.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            Assert.Equal(new[] { "Axis.GetHomeConfig", "Axis.StartHome" }, session.Calls.Select(call => call.Key));
            using (var pending = JsonDocument.Parse(session.Calls.Last().Json))
            {
                Assert.Equal(7u, pending.RootElement.GetProperty("axisIndex").GetUInt32());
                Assert.Equal(35, pending.RootElement.GetProperty("config").GetProperty("mode").GetInt32());
                Assert.Equal(100, pending.RootElement.GetProperty("config").GetProperty("vel_high").GetDouble());
            }
            Assert.Equal("Axis.StartHome", session.Calls.Last().Key);
            page.AbsolutePosition = "123.25";
            await page.MoveAbsoluteCommand.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            Assert.Equal("Axis.MoveAbsoluteEx", session.Calls.Last().Key);
            using (var absolute = JsonDocument.Parse(session.Calls.Last().Json))
            {
                Assert.Equal(123.25, absolute.RootElement.GetProperty("config").GetProperty("position").GetDouble());
            }
            page.Velocity = "80.5";
            page.VelocityDirection = "负向";
            await page.MoveVelocityCommand.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            page.VelocityDirection = "正向";
            Assert.Equal("正向", page.VelocityDirection);
            Assert.Equal("Axis.MoveVelocityEx", session.Calls.Last().Key);
            using var velocity = JsonDocument.Parse(session.Calls.Last().Json);
            Assert.Equal(80.5, velocity.RootElement.GetProperty("config").GetProperty("motion").GetProperty("velocity").GetDouble());
            Assert.Equal("YKE_DIRECTION_NEGATIVE", velocity.RootElement.GetProperty("config").GetProperty("direction").GetString());
            await page.StopCommand.ExecuteAsync(null);
            Assert.Equal(7u, session.StoppedAxis);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Home_ReadFailureNeverRequestsMotion()
    {
        var session = new AxisSession { FailRead = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            vm.AxisPage.AxisIndex = "7";
            await vm.AxisPage.HomeCommand.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            Assert.Equal("Axis.GetHomeConfig", Assert.Single(session.Calls).Key);
            Assert.Contains("read failed", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("[2,2]")]
    [InlineData("[4294967295]")]
    [InlineData("null")]
    public async Task AxisDiscovery_RejectsInvalidControllerResults(string result)
    {
        var session = new AxisSession { AxisList = result };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.AxisPage.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.Empty(vm.AxisPage.AxisNumbers);
            Assert.False(vm.AxisPage.MoveAbsoluteCommand.CanExecute(null));
            Assert.Contains("操作失败", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, false, true)]
    [InlineData(3, true, true)]
    public async Task Selection_ReadsSameAxisInOrderAndSeparatesAlarmBits(uint warnings, bool axisAlarm, bool driveAlarm)
    {
        var session = new AxisSession
        {
            SnapshotStatus = JsonSerializer.Serialize(new
            {
                power_on = "YKE_TRUE", home_switch = "YKE_FALSE", is_homed = "YKE_TRUE",
                limit_switch_pos = 1, limit_switch_neg = 0, warnning = warnings,
                axis_warn_id = "example-axis-code", drv_error_id = 77
            })
        };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            session.Calls.Clear();
            await page.SelectAxisCommand.ExecuteAsync("7");
            Assert.Equal(new[] { "Axis.ReadAxisCommandPosition", "Axis.ReadAxisActualPosition", "Axis.ReadAxisStatusBase" }, session.Calls.Select(call => call.Key));
            Assert.All(session.Calls, call => Assert.Equal("{\"axisIndex\":7}", call.Json));
            Assert.Equal("125.500", page.CommandPosition);
            Assert.Equal("120.250", page.CurrentPosition);
            Assert.True(page.Enabled);
            Assert.False(page.HomeSignal); // 回零完成为 true 不能代替原点信号。
            Assert.True(page.PositiveLimit);
            Assert.False(page.NegativeLimit);
            Assert.Equal(axisAlarm, page.AxisAlarm);
            Assert.Equal(driveAlarm, page.DriveAlarm);
            Assert.Equal("example-axis-code", page.AxisAlarmCode);
            Assert.Equal("77", page.DriveAlarmCode);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Snapshot_ReadFailureAndDisconnectClearOldValuesInsteadOfShowingNormal()
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.True(page.DriveAlarm);
            session.FailOnKey = "Axis.ReadAxisActualPosition";
            await page.SelectAxisCommand.ExecuteAsync("7");
            Assert.Equal("--", page.CommandPosition);
            Assert.Equal("--", page.CurrentPosition);
            Assert.Null(page.Enabled);
            Assert.Null(page.HomeSignal);
            Assert.Null(page.AxisAlarm);
            Assert.Null(page.DriveAlarm);
            Assert.Equal("未知", page.DriveAlarmText);
            Assert.Contains("read failed", vm.StatusMessage);
            session.FailOnKey = null;
            await page.RefreshAxisCommand.ExecuteAsync(null);
            Assert.True(page.Enabled);
            session.FailOnKey = "Axis.ReadAxisStatusBase";
            await page.ReadStatusCommand.ExecuteAsync(null);
            Assert.Null(page.Enabled);
            Assert.Null(page.DriveAlarm);
            session.FailOnKey = null;
            await page.RefreshAxisCommand.ExecuteAsync(null);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.Equal("--", page.CommandPosition);
            Assert.Equal("--", page.CurrentPosition);
            Assert.Equal("未知", page.AxisAlarmText);
            Assert.False(page.SelectAxisCommand.CanExecute("7"));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Snapshot_MissingOrInvalidFlagsRemainUnknown()
    {
        var session = new AxisSession { SnapshotStatus = "{\"power_on\":0,\"home_switch\":null,\"warnning\":\"invalid\"}" };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await vm.AxisPage.ReadAllAxesCommand.ExecuteAsync(null);
            Assert.Equal("未使能", vm.AxisPage.EnabledText);
            Assert.Null(vm.AxisPage.HomeSignal);
            Assert.Null(vm.AxisPage.PositiveLimit);
            Assert.Null(vm.AxisPage.NegativeLimit);
            Assert.Null(vm.AxisPage.AxisAlarm);
            Assert.Null(vm.AxisPage.DriveAlarm);
            Assert.Equal("--", vm.AxisPage.AxisAlarmCode);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Selection_BusyReadKeepsCapturedAxisAndStillAllowsStop()
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            await page.ReadAllAxesCommand.ExecuteAsync(null);
            session.Calls.Clear();
            session.BlockSnapshot = true;
            var reading = page.SelectAxisCommand.ExecuteAsync("7");
            await session.SnapshotEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(vm.IsBusy);
            Assert.Equal("--", page.CurrentPosition);
            page.AxisIndex = "21";
            Assert.Equal("7", page.AxisIndex);
            Assert.False(page.SelectAxisCommand.CanExecute("21"));
            Assert.True(page.StopCommand.CanExecute(null));
            await page.StopCommand.ExecuteAsync(null);
            Assert.Equal(7u, session.StoppedAxis);
            session.SnapshotRelease.Set();
            await reading;
            Assert.All(session.Calls, call => Assert.Equal("{\"axisIndex\":7}", call.Json));
            Assert.Equal("120.250", page.CurrentPosition);
        }
        finally
        {
            session.SnapshotRelease.Set();
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task DirectMotion_LocksCapturedParametersRejectsDuplicatesAndKeepsStopAvailable()
    {
        var session = new AxisSession { BlockCommand = "Axis.MoveAbsoluteEx" };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            page.AxisIndex = "7";
            page.AbsolutePosition = "42";
            page.AbsoluteMotion.Velocity = "33";
            var execution = page.MoveAbsoluteCommand.ExecuteAsync(null);
            await session.SnapshotEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(vm.IsBusy);
            Assert.False(vm.IsConfirmationPending);
            page.AxisIndex = "21";
            page.AbsolutePosition = "99";
            page.AbsoluteMotion.Velocity = "999";
            Assert.Equal("7", page.AxisIndex);
            Assert.Equal("42", page.AbsolutePosition);
            Assert.Equal("33", page.AbsoluteMotion.Velocity);
            Assert.False(page.MoveRelativeCommand.CanExecute(null));
            await page.MoveAbsoluteCommand.ExecuteAsync(null);
            Assert.Single(session.Calls);
            Assert.True(page.StopCommand.CanExecute(null));
            await page.StopCommand.ExecuteAsync(null);
            Assert.Equal(7u, session.StoppedAxis);
            session.SnapshotRelease.Set();
            await execution;
            using var request = JsonDocument.Parse(session.Calls[0].Json);
            Assert.Equal(7u, request.RootElement.GetProperty("axisIndex").GetUInt32());
            Assert.Equal(42, request.RootElement.GetProperty("config").GetProperty("position").GetDouble());
        }
        finally
        {
            session.SnapshotRelease.Set();
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("relative", "Axis.MoveRelativeEx")]
    [InlineData("absolute", "Axis.MoveAbsoluteEx")]
    [InlineData("velocity", "Axis.MoveVelocityEx")]
    public async Task MotionTabs_SendIndependentSpeedParametersDirectly(string tab, string key)
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            page.AxisIndex = "7";
            var parameters = tab switch { "relative" => page.RelativeMotion, "absolute" => page.AbsoluteMotion, _ => page.VelocityMotion };
            parameters.Velocity = "33.25";
            parameters.StartVelocity = "1";
            parameters.StopVelocity = "2";
            parameters.Acceleration = "123";
            parameters.Deceleration = "456";
            parameters.AccelerationJerk = "789";
            parameters.DecelerationJerk = "987";
            page.RelativeDistance = "-8";
            page.AbsolutePosition = "42";
            var command = tab switch { "relative" => page.MoveRelativeCommand, "absolute" => page.MoveAbsoluteCommand, _ => page.MoveVelocityCommand };
            await command.ExecuteAsync(null);
            Assert.False(vm.IsConfirmationPending);
            parameters.Velocity = "999";
            Assert.Equal("999", parameters.Velocity);
            Assert.Equal(key, Assert.Single(session.Calls).Key);
            using var request = JsonDocument.Parse(session.Calls[0].Json);
            var config = request.RootElement.GetProperty("config");
            var motion = config.GetProperty("motion");
            Assert.Equal(33.25, motion.GetProperty("velocity").GetDouble());
            Assert.Equal(1, motion.GetProperty("start_velocity").GetDouble());
            Assert.Equal(2, motion.GetProperty("stop_velocity").GetDouble());
            Assert.Equal(123, motion.GetProperty("acceleration").GetDouble());
            Assert.Equal(456, motion.GetProperty("deceleration").GetDouble());
            Assert.Equal(789, motion.GetProperty("jerk_acc").GetDouble());
            Assert.Equal(987, motion.GetProperty("jerk_dec").GetDouble());
            if (tab == "relative") Assert.Equal(-8, config.GetProperty("distance").GetDouble());
            if (tab == "absolute") Assert.Equal(42, config.GetProperty("position").GetDouble());
            if (tab != "absolute") Assert.Equal("100", page.AbsoluteMotion.Velocity);
            if (tab != "relative") Assert.Equal("100", page.RelativeMotion.Velocity);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task HomeTab_AppliesSettingsAndPreservesUnexposedControllerFields()
    {
        var session = new AxisSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            page.AxisIndex = "7";
            page.HomeMotion.Mode = "17";
            page.HomeMotion.SearchVelocity = "60";
            page.HomeMotion.CrawlVelocity = "6";
            page.HomeMotion.Acceleration = "250";
            page.HomeMotion.Jerk = "500";
            page.HomeMotion.Offset = "-2";
            page.HomeMotion.ClearPositionAfterHome = false;
            await page.HomeCommand.ExecuteAsync(null);
            Assert.Equal(new[] { "Axis.GetHomeConfig", "Axis.StartHome" }, session.Calls.Select(call => call.Key));
            using var request = JsonDocument.Parse(session.Calls.Last().Json);
            using var original = JsonDocument.Parse(session.HomeConfig);
            var config = request.RootElement.GetProperty("config");
            Assert.Equal(17, config.GetProperty("mode").GetInt32());
            Assert.Equal(60, config.GetProperty("vel_high").GetDouble());
            Assert.Equal(6, config.GetProperty("vel_low").GetDouble());
            Assert.Equal(250, config.GetProperty("acceleration").GetDouble());
            Assert.Equal(500, config.GetProperty("jerk").GetDouble());
            Assert.Equal(-2, config.GetProperty("offset").GetDouble());
            Assert.Equal("YKE_TRUE", config.GetProperty("keep_position").GetString());
            Assert.Equal(original.RootElement.GetProperty("clear_encoder").GetRawText(), config.GetProperty("clear_encoder").GetRawText());
            Assert.Equal(original.RootElement.GetProperty("res1").GetRawText(), config.GetProperty("res1").GetRawText());
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task MotionTabs_InvalidParameterDisablesOnlyItsOwnMovement()
    {
        var vm = new MainWindowViewModel(new AxisSession());
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            page.AxisIndex = "7";
            page.RelativeMotion.Acceleration = "0";
            Assert.False(page.MoveRelativeCommand.CanExecute(null));
            Assert.True(page.MoveAbsoluteCommand.CanExecute(null));
            Assert.True(page.MoveVelocityCommand.CanExecute(null));
            page.AbsoluteMotion.StartVelocity = "NaN";
            Assert.False(page.MoveAbsoluteCommand.CanExecute(null));
            page.VelocityMotion.DecelerationJerk = "-1";
            Assert.False(page.MoveVelocityCommand.CanExecute(null));
            page.HomeMotion.CrawlVelocity = "0";
            Assert.False(page.HomeCommand.CanExecute(null));
            Assert.False(vm.IsConfirmationPending);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    internal sealed class AxisSession : YkDiagnosticSession
    {
        public override bool IsConnected => Connected;
        public override bool IsControllerConnected => Connected;
        public bool Connected;
        public bool FailRead;
        public string AxisList = "[2,7,21]";
        public string SnapshotStatus = "{\"power_on\":\"YKE_TRUE\",\"home_switch\":\"YKE_FALSE\",\"is_homed\":\"YKE_TRUE\",\"limit_switch_pos\":\"YKE_TRUE\",\"limit_switch_neg\":\"YKE_FALSE\",\"warnning\":2,\"axis_warn_id\":0,\"drv_error_id\":77}";
        public string CommandPositionResult = "125.5";
        public string ActualPositionResult = "120.25";
        public TaskCompletionSource? NextSnapshotRead;
        public string? FailOnKey;
        public bool BlockSnapshot;
        public string? BlockCommand;
        public TaskCompletionSource SnapshotEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim SnapshotRelease { get; } = new(false);
        public uint? StoppedAxis;
        public List<(string Key, string Json)> Calls { get; } = new();
        public string HomeConfig
        {
            get
            {
                using var template = JsonDocument.Parse(Commands.Single(command => command.Key == "Axis.StartHome").ParameterTemplate);
                return JsonSerializer.Serialize(template.RootElement.GetProperty("config"));
            }
        }
        public override void ConnectLocal() => Connected = true;
        public override void Disconnect() => Connected = false;
        public override void Dispose()
        {
            Connected = false;
            SnapshotRelease.Dispose();
        }
        public override void StopAxis(uint axisIndex) => StoppedAxis = axisIndex;
        public override string Execute(string key, string json)
        {
            Calls.Add((key, json));
            if (FailRead || key == FailOnKey) throw new InvalidOperationException("read failed");
            if (BlockSnapshot && key == "Axis.ReadAxisCommandPosition" || key == BlockCommand)
            {
                SnapshotEntered.TrySetResult();
                if (!SnapshotRelease.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Test snapshot release missing");
            }
            if (key == "Axis.ReadAxisStatusBase") NextSnapshotRead?.TrySetResult();
            return key switch
            {
                "Axis.GetAxisList" => AxisList,
                "Axis.GetHomeConfig" => HomeConfig,
                "Axis.ReadAxisCommandPosition" => CommandPositionResult,
                "Axis.ReadAxisActualPosition" => ActualPositionResult,
                "Axis.ReadAxisStatusBase" => SnapshotStatus,
                _ => "accepted"
            };
        }
    }
}
