using System.Diagnostics;
using Motion.Models;
using RunTimeData.Models;

namespace Motion.Services;

/// <summary>通过运控管理器执行单轴绝对示教运动，核对到位和停止回读。</summary>
public sealed class TeachMotionControl
{
    public TeachMotionControl(MotionControlManager manager) => _manager = manager;

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(3);
    private const decimal PositionTolerance = 0.01m;
    private readonly MotionControlManager _manager;

    public sealed class StopUnconfirmedException(string message, Exception innerException) : InvalidOperationException(message, innerException);

    /// <summary>轴名必须唯一，轴号与控制器标识必须与保存的示教点一致。</summary>
    public AxisRuntimeState? ReadAxis(TeachAxis identity)
    {
        var snapshot = _manager.RuntimeDataStore.Current;
        if (_manager.ConnectionState != MotionConnectionState.Connected || snapshot.ConnectionState != MotionConnectionState.Connected)
            return null;

        var matches = snapshot.Axes.Where(axis => string.Equals(axis.AxisId, identity.AxisName, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].AxisNo != identity.AxisNo || string.IsNullOrWhiteSpace(identity.ControllerId) ||
            !string.Equals(matches[0].ControllerId, identity.ControllerId, StringComparison.OrdinalIgnoreCase)) return null;
        return matches[0];
    }

    public string? GetMoveBlockReason(TeachAxis identity, decimal target)
    {
        var axis = ReadAxis(identity);
        if (axis is null) return "轴映射或运行状态未确认。";
        var error = CheckMotionState(axis, target);
        if (error is not null) return error;
        return axis.IsMoving || axis.IsMotionDone != true ? "轴正在运动或上一指令尚未完成。" : null;
    }

    /// <summary>调用方先刷新快照。调用后等待控制器完成位和实际位置，失败或取消时只停止本次轴。</summary>
    public async Task<MotionOperationResult> MoveAsync(TeachAxis identity, AxisManualMotionRequest request, TimeSpan timeout, CancellationToken token)
    {
        if (request.Mode != AxisManualMotionMode.Absolute || !string.Equals(request.AxisId, identity.AxisName, StringComparison.OrdinalIgnoreCase)
            || request.Motion?.Velocity is null or <= 0 || timeout <= TimeSpan.Zero)
            return MotionOperationResult.Failed("示教需要同一轴的绝对运动、正运行速度和有效超时。", identity.AxisName);

        request.Validate();
        var blocked = GetMoveBlockReason(identity, request.Position);
        if (blocked is not null) return MotionOperationResult.Failed(blocked, identity.AxisName);
        token.ThrowIfCancellationRequested();
        try
        {
            var result = await _manager.ExecuteAxisMotionAsync(request, token).ConfigureAwait(false);
            if (!result.Success) throw new InvalidOperationException(result.Message);

            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var axis = ReadAxis(identity) ?? throw new InvalidOperationException("示教轴回读丢失。");
                if (CheckMotionState(axis, request.Position) is { } error) throw new InvalidOperationException(error);
                if (axis.IsMotionDone == true && !axis.IsMoving && Math.Abs(axis.Position - request.Position) <= PositionTolerance &&
                    (axis.CommandPosition is not { } planned || Math.Abs(planned - request.Position) <= PositionTolerance))
                    return MotionOperationResult.Ok("示教点已到位。", identity.AxisName);

                var remaining = timeout - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero) throw new TimeoutException("示教点到位超时。");
                await Task.Delay(remaining < PollInterval ? remaining : PollInterval, token).ConfigureAwait(false);
                await _manager.RefreshRuntimeDataAsync(token).ConfigureAwait(false);
            }
        }
        catch (Exception motionError)
        {
            // 下发报错时驱动也可能已接受指令，取消标记不能阻止本次停止确认。
            try
            {
                await StopAsync(identity).ConfigureAwait(false);
            }
            catch (Exception stopError)
            {
                throw new StopUnconfirmedException($"示教轴 {identity.AxisName} 停止未确认：{stopError.Message}（{motionError.Message}）",
                    new AggregateException(motionError, stopError));
            }
            throw;
        }
    }

    public async Task StopAsync(TeachAxis identity)
    {
        // 断线或失去身份确认后不能通过同名轴向其他控制器下发停止。
        var axis = ReadAxis(identity) ?? throw new InvalidOperationException("无法确认要停止的示教轴。");
        var result = await _manager.StopAsync(axis.AxisId).ConfigureAwait(false);
        if (!result.Success) throw new InvalidOperationException(result.Message);

        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            axis = ReadAxis(identity) ?? throw new InvalidOperationException("无法读取示教轴的停止状态。");
            if (!axis.IsMoving && axis.IsMotionDone == true) return;
            if (elapsed.Elapsed >= StopTimeout) throw new TimeoutException("等待示教轴停止超时。");
            await Task.Delay(PollInterval).ConfigureAwait(false);
            await _manager.RefreshRuntimeDataAsync().ConfigureAwait(false);
        }
    }

    private string? CheckMotionState(AxisRuntimeState axis, decimal target)
    {
        if (_manager.RuntimeDataStore.Current.EmergencyStopActive || !axis.IsEnabled || !axis.IsHomed ||
            axis.AlarmCode != 0 || axis.DriveAlarmActive == true || axis.DriveAlarmCode is > 0)
            return "轴未使能、未回零，或存在报警/急停。";
        if (!axis.IsMotionDone.HasValue) return "控制器未提供轴运动完成信号。";
        if ((target > axis.Position && axis.PositiveLimit == true) || (target < axis.Position && axis.NegativeLimit == true))
            return "目标方向限位已触发。";
        return null;
    }
}
