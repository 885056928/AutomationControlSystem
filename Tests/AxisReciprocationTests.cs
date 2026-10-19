using System.Text.Json;
using System.Text.Json.Nodes;
using Hardware.Diagnostics;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

/// <summary>模拟完成、故障与取消时序，不加载设备 DLL 或连接实际轴。</summary>
public sealed class AxisReciprocationTests
{
    [Fact]
    public void Run_WaitsForArrivalAndReturnsToStartForEachCycle()
    {
        using var session = new ReciprocatingSession();
        var result = AxisReciprocation.Run(session, Request(session, 2), CancellationToken.None);
        Assert.Equal(new double[] { 0, 10, 0, 10, 0 }, session.Targets);
        Assert.Equal(0, session.Stops);
        Assert.Contains("共 2 次", result);
        Assert.True(session.ReadsWhileMoving >= 5);
    }

    [Fact]
    public void Run_CancelDuringMovementStopsWithoutSendingNextSegment()
    {
        using var cancellation = new CancellationTokenSource();
        using var session = new ReciprocatingSession { OnMove = cancellation.Cancel };
        var result = AxisReciprocation.Run(session, Request(session, 2), cancellation.Token);
        Assert.Single(session.Targets);
        Assert.Equal(1, session.Stops);
        Assert.Contains("取消", result);
    }

    [Fact]
    public void Run_CancelBeforeStartNeverMovesOrStops()
    {
        using var session = new ReciprocatingSession();
        var result = AxisReciprocation.Run(session, Request(session, 1), new CancellationToken(true));
        Assert.Empty(session.Targets);
        Assert.Equal(0, session.Stops);
        Assert.Contains("未下发运动", result);
    }

    [Theory]
    [InlineData("alarm")]
    [InlineData("offline")]
    [InlineData("power")]
    [InlineData("emergency")]
    [InlineData("read")]
    [InlineData("move")]
    public void Run_FaultAfterMoveStopsAndDoesNotContinue(string fault)
    {
        using var session = new ReciprocatingSession { FaultAfterMove = fault };
        Assert.Throws<InvalidOperationException>(() => AxisReciprocation.Run(session, Request(session, 2), CancellationToken.None));
        Assert.Single(session.Targets);
        Assert.Equal(1, session.Stops);
    }

    [Fact]
    public void Run_TimeoutAndStopFailureAreBothPreserved()
    {
        using var session = new ReciprocatingSession { NeverArrives = true, FailStop = true };
        var request = Request(session, 1) with { SegmentTimeoutSeconds = 0.001 };
        var error = Assert.Throws<AggregateException>(() => AxisReciprocation.Run(session, request, CancellationToken.None));
        Assert.IsType<TimeoutException>(error.InnerExceptions[0]);
        Assert.Contains("stop failed", error.InnerExceptions[1].Message);
        Assert.Single(session.Targets);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Run_IdleWithoutDoneOrArrivalCannotStartNextSegment(bool wrongPosition)
    {
        using var session = new ReciprocatingSession { WrongPosition = wrongPosition, NeverDone = !wrongPosition };
        var request = Request(session, 1) with { SegmentTimeoutSeconds = 0.15 };
        Assert.Throws<TimeoutException>(() => AxisReciprocation.Run(session, request, CancellationToken.None));
        Assert.Single(session.Targets);
        Assert.Equal(1, session.Stops);
    }

    [Fact]
    public void Run_RejectsDifferentAxisAndIdenticalPositionsBeforeMoving()
    {
        using var session = new ReciprocatingSession();
        var request = Request(session, 1);
        Assert.Throws<ArgumentException>(() => AxisReciprocation.Run(session, request with { Axis = 7 }, CancellationToken.None));
        Assert.Throws<ArgumentException>(() => AxisReciprocation.Run(session, request with { EndJson = request.StartJson }, CancellationToken.None));
        Assert.Empty(session.Targets);
    }

    [Fact]
    public async Task ViewModel_ConfirmsCapturedRequestAndRejectsInvalidInputs()
    {
        var session = new ReciprocatingSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.AxisPage;
            page.AxisIndex = "2";
            page.ReciprocatingCycles = "0";
            Assert.False(page.ReciprocateCommand.CanExecute(null));
            page.ReciprocatingCycles = "1";
            page.ReciprocatingEnd = "NaN";
            Assert.False(page.ReciprocateCommand.CanExecute(null));
            page.ReciprocatingEnd = "10";
            await page.ReciprocateCommand.ExecuteAsync(null);
            Assert.True(page.IsConfirmationPending);
            Assert.Empty(session.Targets);
            page.ReciprocatingEnd = "20";
            Assert.Equal("10", page.ReciprocatingEnd);
            await vm.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal(new double[] { 0, 10, 0 }, session.Targets);
            Assert.Contains("完成", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ViewModel_StopOrShutdownCancelsActiveCycle(bool shutdown)
    {
        var session = new ReciprocatingSession { NeverArrives = true };
        var vm = new MainWindowViewModel(session);
        var moved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.OnMove = () => moved.TrySetResult();
        try
        {
            vm.AxisPage.AxisIndex = "2";
            await vm.AxisPage.ReciprocateCommand.ExecuteAsync(null);
            var execution = vm.ConfirmCommand.ExecuteAsync(null);
            await moved.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (shutdown) await vm.ShutdownAsync();
            else await vm.AxisPage.StopCommand.ExecuteAsync(null);
            await execution.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Single(session.Targets);
            Assert.Equal(1, session.Stops);
            Assert.False(vm.IsBusy);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    private static AxisReciprocationRequest Request(YkDiagnosticSession session, int cycles)
    {
        string Move(double target)
        {
            var json = JsonNode.Parse(session.Commands.Single(item => item.Key == "Axis.MoveAbsoluteEx").ParameterTemplate)!;
            json["axisIndex"] = 2;
            json["config"]!["position"] = target;
            // 元数据模板保留完整 SDK 结构，只补充真实运动需要的非零速度。
            json["config"]!["motion"]!["velocity"] = 100;
            return json.ToJsonString();
        }
        return new AxisReciprocationRequest(2, Move(0), Move(10), cycles, 2);
    }

    private sealed class ReciprocatingSession : YkDiagnosticSession
    {
        public override bool IsConnected => true;
        public override bool IsControllerConnected => true;
        public List<double> Targets { get; } = [];
        public int Stops { get; private set; }
        public int ReadsWhileMoving { get; private set; }
        public bool NeverArrives { get; init; }
        public bool FailStop { get; init; }
        public bool WrongPosition { get; init; }
        public bool NeverDone { get; init; }
        public string? FaultAfterMove { get; init; }
        public Action? OnMove { get; set; }
        private int _pendingReads;
        private double _target;
        private double _actual;

        public override string Execute(string key, string json)
        {
            switch (key)
            {
                case "Axis.MoveAbsoluteEx":
                    Assert.Equal(0, _pendingReads);
                    using (var request = JsonDocument.Parse(json))
                        _target = request.RootElement.GetProperty("config").GetProperty("position").GetDouble();
                    Targets.Add(_target);
                    _pendingReads = 2;
                    OnMove?.Invoke();
                    if (FaultAfterMove == "move") throw new InvalidOperationException("move failed after acceptance");
                    return "null";
                case "Axis.ReadAxisStatusBase":
                    var fault = Targets.Count > 0 ? FaultAfterMove : null;
                    if (fault == "read") throw new InvalidOperationException("read failed");
                    var moving = _pendingReads > 0 || NeverArrives && Targets.Count > 0;
                    if (_pendingReads > 0 && !NeverArrives) _pendingReads--;
                    if (moving) ReadsWhileMoving++;
                    else _actual = _target + (WrongPosition ? 1 : 0);
                    return JsonSerializer.Serialize(new
                    {
                        power_on = fault == "power" ? 0 : 1, offline = fault == "offline" ? 1 : 0,
                        warnning = fault == "alarm" ? 2 : 0, soft_emg = fault == "emergency" ? 4 : 0,
                        hard_emg = 0, active = moving ? 1 : 0, done = moving || NeverDone ? 0 : 1
                    });
                case "Axis.ReadAxisActualPosition": return JsonSerializer.Serialize(_actual);
                case "Axis.ReadAxisCommandPosition": return JsonSerializer.Serialize(_target);
                default: throw new InvalidOperationException("Unexpected command: " + key);
            }
        }

        public override void StopAxis(uint axis)
        {
            Assert.Equal(2u, axis);
            Stops++;
            if (FailStop) throw new InvalidOperationException("stop failed");
        }

        public override void Dispose() { }
    }
}
