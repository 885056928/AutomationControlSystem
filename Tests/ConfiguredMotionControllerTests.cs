using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Pages.ViewModels;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class ConfiguredMotionControllerTests
{
    [Fact]
    public async Task Router_LoadsOnlyOnConnectAndRoutesConfiguredAxesAndOutputs()
    {
        var first = new RecordingController("A"); var second = new RecordingController("B"); var loaded = 0;
        var router = new ConfiguredMotionController(() =>
        {
            loaded++;
            return [new("Card_A", first, ["A"], ["QA"]), new("Card_B", second, ["B"], ["QB"])];
        });
        await using var manager = new MotionControlManager(router, new RuntimeDataStore());
        Assert.Equal(0, loaded); Assert.Equal(MotionConnectionState.Disconnected, router.ConnectionState);
        Assert.Empty((await router.ReadSnapshotAsync()).Axes);
        await manager.ConnectAsync(); await manager.ConnectAsync();
        Assert.Equal(1, loaded); Assert.Equal(1, first.Connects); Assert.Equal(1, second.Connects);
        Assert.Equal(new[] { "A", "B" }, manager.RuntimeDataStore.Current.Axes.Select(axis => axis.AxisId));
        Assert.Equal(2, manager.RuntimeDataStore.Current.DigitalIo.Points.Count);
        await manager.EnableAxisAsync("B", true); Assert.Equal(0, first.Commands); Assert.Equal(1, second.Commands);
        await manager.WriteDigitalOutputAsync("QA", true); Assert.Equal(1, first.Commands);
        Assert.False((await manager.EnableAxisAsync("missing", true)).Success);
        Assert.False((await manager.WriteDigitalOutputAsync("input-only", true)).Success);
    }

    [Fact]
    public async Task ConnectFailure_RollsBackEarlierConnectionsAndNeverUsesSimulationFallback()
    {
        var first = new RecordingController("A"); var rejected = new RecordingController("B") { RejectConnect = true }; var last = new RecordingController("C");
        var router = new ConfiguredMotionController(() => [new("A", first, ["A"], []), new("B", rejected, ["B"], []), new("C", last, ["C"], [])]);
        var result = await router.ConnectAsync();
        Assert.False(result.Success); Assert.Equal(MotionConnectionState.Fault, router.ConnectionState);
        Assert.Equal(0, last.Connects); Assert.Equal(MotionConnectionState.Disconnected, first.ConnectionState);
        await router.DisposeAsync();
        Assert.Equal(1, first.Disposals); Assert.Equal(1, rejected.Disposals); Assert.Equal(1, last.Disposals);
    }

    [Fact]
    public async Task EmergencyAndCleanup_AttemptEveryControllerDespiteOneFailure()
    {
        var first = new RecordingController("A") { FailEmergency = true }; var second = new RecordingController("B");
        var router = new ConfiguredMotionController(() => [new("A", first, ["A"], []), new("B", second, ["B"], [])]);
        await router.ConnectAsync();
        await Assert.ThrowsAsync<AggregateException>(() => router.EmergencyStopAsync());
        Assert.Equal(1, second.Emergencies);
        await router.DisposeAsync(); Assert.Equal(1, first.Disposals); Assert.Equal(1, second.Disposals);
    }

    [Fact]
    public async Task StartupConnection_IsIdempotentAndShutdownAwaitsCancellationAndDisposal()
    {
        var device = new RecordingController("A") { BlockConnect = true };
        var session = new MotionControlSessionViewModel(new MotionControlManager(device, new RuntimeDataStore()), new FakeUserService(), null);
        var task = session.InitializeAsync();
        Assert.Same(task, session.InitializeAsync());
        await device.ConnectEntered.Task.WaitAsync(TimeSpan.FromSeconds(3)); Assert.True(session.IsBusy);
        await session.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(3)); await task;
        Assert.Equal(1, device.Connects); Assert.Equal(1, device.Disposals); Assert.False(session.IsStateConfirmed);
    }

    internal sealed class RecordingController(string id) : MotionControllerBase
    {
        private MotionConnectionState _state;
        public int Connects, Commands, Disposals, Emergencies;
        public bool RejectConnect, BlockConnect, FailEmergency;
        public Action? BeforeDispose;
        public TaskCompletionSource? ConnectRelease;
        public TaskCompletionSource ConnectEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override string ControllerName => id;
        public override MotionConnectionState ConnectionState => _state;
        protected override bool EmergencyStopActive => false;
        protected override async Task<MotionOperationResult> ConnectCoreAsync(CancellationToken token)
        {
            Connects++; ConnectEntered.TrySetResult();
            if (ConnectRelease is not null) await ConnectRelease.Task.WaitAsync(token);
            if (BlockConnect) await Task.Delay(Timeout.Infinite, token);
            if (RejectConnect) return MotionOperationResult.Failed("connect rejected");
            _state = MotionConnectionState.Connected; return MotionOperationResult.Ok("connected");
        }
        protected override Task<MotionOperationResult> DisconnectCoreAsync(CancellationToken token) { _state = MotionConnectionState.Disconnected; return Ok(); }
        protected override Task<MotionOperationResult> EnableAxisCoreAsync(string axis, bool enabled, CancellationToken token) { Commands++; return Ok(); }
        protected override Task<MotionOperationResult> HomeCoreAsync(string axis, CancellationToken token) => Ok();
        protected override Task<MotionOperationResult> MoveAbsoluteCoreAsync(string axis, decimal position, decimal velocity, CancellationToken token) => Ok();
        protected override Task<MotionOperationResult> MoveRelativeCoreAsync(string axis, decimal distance, decimal velocity, CancellationToken token) => Ok();
        protected override Task<MotionOperationResult> StopCoreAsync(string axis, CancellationToken token) => Ok();
        protected override Task<MotionOperationResult> EmergencyStopCoreAsync(CancellationToken token) { Emergencies++; if (FailEmergency) throw new InvalidOperationException("emergency failed"); return Ok(); }
        protected override Task<MotionRuntimeSnapshot> ReadSnapshotCoreAsync(CancellationToken token) => Task.FromResult(new MotionRuntimeSnapshot { ConnectionState = _state, Axes = [new() { AxisId = id }] });
        protected override Task<DigitalIoSnapshot> ReadDigitalIoCoreAsync(CancellationToken token) => Task.FromResult(new DigitalIoSnapshot { IsSupported = true, Points = [new() { PointId = "Q" + id, Direction = DigitalIoDirection.Output }] });
        protected override Task<MotionOperationResult> WriteDigitalOutputCoreAsync(string point, bool value, CancellationToken token) { Commands++; return Ok(); }
        protected override ValueTask DisposeResourcesCoreAsync()
        {
            BeforeDispose?.Invoke();
            Disposals++;
            return ValueTask.CompletedTask;
        }
        private static Task<MotionOperationResult> Ok() => Task.FromResult(MotionOperationResult.Ok("ok"));
    }
}
