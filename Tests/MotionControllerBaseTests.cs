using System.IO;
using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Pages.ViewModels;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class MotionControllerBaseTests
{
    [Fact]
    public async Task OlderRefresh_CannotOverwriteEmergencySnapshot()
    {
        var controller = new TestController();
        var store = new RuntimeDataStore();
        var manager = new MotionControlManager(controller, store);
        await manager.ConnectAsync();
        controller.BlockNextIoRead = true;
        var oldRefresh = manager.RefreshRuntimeDataAsync();
        await controller.IoReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await manager.EmergencyStopAsync();
        Assert.True(store.Current.EmergencyStopActive);
        controller.CompleteIoRead.TrySetResult();
        await oldRefresh;
        Assert.True(store.Current.EmergencyStopActive);
        await manager.DisposeAsync();
    }

    [Fact]
    public async Task FailedDisconnectResult_IsReportedAfterResourceRelease()
    {
        var controller = new TestController { RejectClose = true };
        await Assert.ThrowsAsync<AggregateException>(async () => await controller.DisposeAsync());
        Assert.Equal(1, controller.DisposeCount);
    }

    [Fact]
    public async Task Base_OptionalIoAndFailedCloseStillReleaseResources()
    {
        var controller = new TestController { FailClose = true };
        await controller.ConnectAsync();
        await Assert.ThrowsAsync<AggregateException>(async () => await controller.DisposeAsync());
        Assert.Equal(1, controller.DisposeCount);
        await controller.DisposeAsync();
        Assert.Equal(1, controller.DisposeCount);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => controller.ConnectAsync());
    }

    [Fact]
    public async Task Emergency_DoesNotWaitForMovementAndShutdownCancelsPendingTask()
    {
        var controller = new TestController { BlockMovement = true };
        var session = new MotionControlSessionViewModel(new MotionControlManager(controller, new RuntimeDataStore()), new FakeUserService(), null);
        using var files = new AxisControlConfigFixture();
        files.Service.Save([new() { AxisNo = 42, AxisName = "42", Type = "Test" }]);
        using var axis = new AxisControlViewModel(session, files.Service);
        axis.SelectedConfiguredAxis = axis.ConfiguredAxes[0];
        await axis.ConnectCommand.ExecuteAsync(null);
        await axis.EnableCommand.ExecuteAsync(null);
        var move = axis.MoveAbsoluteCommand.ExecuteAsync(null);
        await controller.MovementEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(session.IsBusy);
        Assert.True(axis.EmergencyStopCommand.CanExecute(null));
        await axis.EmergencyStopCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(session.Snapshot.EmergencyStopActive);
        Assert.True(axis.StopCommand.CanExecute(null));
        await session.ShutdownAsync().WaitAsync(TimeSpan.FromSeconds(3));
        await move;
        Assert.Contains(axis.OperationLogs, line => line.Contains("Motion_LogCancelled", StringComparison.Ordinal) || line.Contains("取消", StringComparison.Ordinal));
        Assert.Equal(1, controller.DisposeCount);
    }

    [Fact]
    public async Task OutputReadFailure_DoesNotPublishRequestedValue()
    {
        var controller = new TestController();
        var session = new MotionControlSessionViewModel(new MotionControlManager(controller, new RuntimeDataStore()), new FakeUserService(), null);
        using var config = new IoControlConfigFixture();
        config.Service.SaveOutputs([new() { Id = "DO99", Name = "Output99" }]);
        using var io = new IoControlViewModel(session, config.Service);
        await io.ConnectCommand.ExecuteAsync(null);
        Assert.False(io.SelectedOutput!.Value);
        controller.FailIoRead = true;
        await io.ToggleOutputCommand.ExecuteAsync(io.SelectedOutput);
        Assert.Null(io.SelectedOutput!.Value);
        Assert.False(session.IsStateConfirmed);
        Assert.False(io.SetOutputOnCommand.CanExecute(null));
        controller.FailIoRead = false;
        await io.RefreshCommand.ExecuteAsync(null);
        Assert.True(io.SelectedOutput!.Value);
        await session.ShutdownAsync();
    }

    [Fact]
    public async Task Pages_ShowEmptyAndRemovedSelectionAndDeniedExecution()
    {
        var controller = new TestController();
        var users = new FakeUserService();
        var session = new MotionControlSessionViewModel(new MotionControlManager(controller, new RuntimeDataStore()), users, null);
        using var axis = new AxisControlViewModel(session);
        using var config = new IoControlConfigFixture();
        config.Service.SaveOutputs([new() { Id = "DO99", Name = "Output99" }]);
        using var io = new IoControlViewModel(session, config.Service);
        await axis.ConnectCommand.ExecuteAsync(null);
        controller.NoAxes = true;
        controller.NoIo = true;
        await io.RefreshCommand.ExecuteAsync(null);
        Assert.Null(axis.SelectedAxis);
        Assert.False(axis.HomeCommand.CanExecute(null));
        Assert.All(io.Outputs, point => Assert.Null(point.Value));
        Assert.False(io.SetOutputOnCommand.CanExecute(null));
        users.SignOut();
        var sent = false;
        await session.ExecuteAsync("AxisControl", token => { sent = true; return controller.ConnectAsync(token); });
        Assert.False(sent);
        await session.ShutdownAsync();
    }

    internal sealed class TestController : MotionControllerBase
    {
        private bool _emergency;
        private bool _enabled;
        private bool _output;
        private MotionConnectionState _state;
        public bool FailClose { get; set; }
        public bool RejectClose { get; set; }
        public bool BlockNextIoRead { get; set; }
        public TaskCompletionSource IoReadEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CompleteIoRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool FailIoRead { get; set; }
        public bool BlockMovement { get; set; }
        public bool NoAxes { get; set; }
        public bool NoIo { get; set; }
        public int DisposeCount { get; private set; }
        public TaskCompletionSource MovementEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _movement = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override string ControllerName => "Test Card";
        public override MotionConnectionState ConnectionState => _state;
        protected override bool EmergencyStopActive => _emergency;
        protected override Task<MotionOperationResult> ConnectCoreAsync(CancellationToken token) { _state = MotionConnectionState.Connected; return Ok(); }
        protected override Task<MotionOperationResult> DisconnectCoreAsync(CancellationToken token)
        {
            _state = MotionConnectionState.Disconnected;
            if (FailClose) throw new IOException("close failed");
            if (RejectClose) return Task.FromResult(MotionOperationResult.Failed("disconnect rejected"));
            return Ok();
        }
        protected override Task<MotionOperationResult> EnableAxisCoreAsync(string axisId, bool enabled, CancellationToken token) { _enabled = enabled; return Ok(); }
        protected override Task<MotionOperationResult> HomeCoreAsync(string axisId, CancellationToken token) => Ok();
        // 该测试驱动显式支持新参数入口，继续用同一个阻塞动作验证停止、取消和读取失败边界。
        protected override Task<MotionOperationResult> ExecuteAxisMotionCoreAsync(Motion.Models.AxisManualMotionRequest request, CancellationToken token)
            => request.Mode switch
            {
                Motion.Models.AxisManualMotionMode.Home => HomeCoreAsync(request.AxisId, token),
                Motion.Models.AxisManualMotionMode.Relative => MoveRelativeCoreAsync(request.AxisId, request.Position, request.Motion?.Velocity ?? 1, token),
                Motion.Models.AxisManualMotionMode.Absolute => MoveAbsoluteCoreAsync(request.AxisId, request.Position, request.Motion?.Velocity ?? 1, token),
                _ => Task.FromResult(MotionOperationResult.Failed("不支持 Jog", request.AxisId))
            };
        protected override async Task<MotionOperationResult> MoveAbsoluteCoreAsync(string axisId, decimal position, decimal velocity, CancellationToken token)
        {
            MovementEntered.TrySetResult();
            if (BlockMovement) await _movement.Task.WaitAsync(token);
            return MotionOperationResult.Ok("moved");
        }
        protected override Task<MotionOperationResult> MoveRelativeCoreAsync(string axisId, decimal distance, decimal velocity, CancellationToken token) => MoveAbsoluteCoreAsync(axisId, distance, velocity, token);
        protected override Task<MotionOperationResult> StopCoreAsync(string axisId, CancellationToken token) => Ok();
        protected override Task<MotionOperationResult> EmergencyStopCoreAsync(CancellationToken token) { _emergency = true; return Ok(); }
        protected override Task<MotionRuntimeSnapshot> ReadSnapshotCoreAsync(CancellationToken token) => Task.FromResult(new MotionRuntimeSnapshot
        {
            ConnectionState = _state, EmergencyStopActive = _emergency,
            Axes = NoAxes ? [] : [new AxisRuntimeState { AxisId = "42", DisplayName = "Sparse axis", IsEnabled = _enabled }]
        });
        protected override async Task<DigitalIoSnapshot> ReadDigitalIoCoreAsync(CancellationToken token)
        {
            if (BlockNextIoRead)
            {
                BlockNextIoRead = false;
                IoReadEntered.TrySetResult();
                await CompleteIoRead.Task.WaitAsync(token);
            }
            if (FailIoRead) throw new IOException("read failed");
            return new DigitalIoSnapshot { IsSupported = true, Points = NoIo ? [] : [new DigitalIoRuntimeState { PointId = "DO99", Direction = DigitalIoDirection.Output, Value = _output }] };
        }
        protected override Task<MotionOperationResult> WriteDigitalOutputCoreAsync(string pointId, bool value, CancellationToken token) { _output = value; return Ok(); }
        protected override ValueTask DisposeResourcesCoreAsync() { DisposeCount++; return ValueTask.CompletedTask; }
        private static Task<MotionOperationResult> Ok() => Task.FromResult(MotionOperationResult.Ok("ok"));
    }
}
