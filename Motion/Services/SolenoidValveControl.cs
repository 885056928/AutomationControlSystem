using System.Diagnostics;
using Motion.Models;
using RunTimeData.Models;

namespace Motion.Services;

/// <summary>通过运控层的数字 IO 控制单输出电磁阀，使用两个独立输入确认位置。</summary>
public sealed class SolenoidValveControl
{
    public SolenoidValveControl(IoPoint output, IoPoint extendedInput, IoPoint retractedInput, bool extendOn, TimeSpan timeout)
    {
        if (string.Equals(extendedInput.Id, retractedInput.Id, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("伸出和缩回到位必须使用两个独立的输入点位。", nameof(retractedInput));
        }
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        _output = output;
        _extendedInput = extendedInput;
        _retractedInput = retractedInput;
        _extendOn = extendOn;
        _timeout = timeout;
    }

    private static readonly TimeSpan FeedbackInterval = TimeSpan.FromMilliseconds(100);
    private readonly IoPoint _output;
    private readonly IoPoint _extendedInput;
    private readonly IoPoint _retractedInput;
    private readonly bool _extendOn;
    private readonly TimeSpan _timeout;

    public sealed record IoPoint(string Id, string ControllerId, bool Reverse);

    /// <summary>按 IO 配置转换逻辑值。回读缺失、地址重复或控制器身份不符时返回未知。</summary>
    public (bool? Extended, bool? Retracted, bool? Output) ReadState(MotionRuntimeSnapshot snapshot)
    {
        if (snapshot.ConnectionState != MotionConnectionState.Connected || !snapshot.DigitalIo.IsSupported)
        {
            return (null, null, null);
        }

        var points = snapshot.DigitalIo.Points;
        return (ReadPoint(points, _extendedInput, DigitalIoDirection.Input),
            ReadPoint(points, _retractedInput, DigitalIoDirection.Input),
            ReadPoint(points, _output, DigitalIoDirection.Output));
    }

    /// <summary>使用当前已回读的 IO 验证映射，只下发一次输出，等待目标传感器独立到位。</summary>
    public async Task<MotionOperationResult> SetPositionAsync(MotionControlManager manager, bool extend, CancellationToken token)
    {
        var snapshot = manager.RuntimeDataStore.Current;
        var error = CheckFeedback(snapshot, ReadState(snapshot));
        if (error is not null) return MotionOperationResult.Failed(error);

        var requestedOutput = extend == _extendOn;
        var writeResult = await manager.WriteDigitalOutputAsync(_output.Id, requestedOutput != _output.Reverse, token).ConfigureAwait(false);
        if (!writeResult.Success) return writeResult;

        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            snapshot = manager.RuntimeDataStore.Current;
            var state = ReadState(snapshot);
            error = CheckFeedback(snapshot, state);
            if (error is not null) return MotionOperationResult.Failed(error);
            if (state.Output != requestedOutput) return MotionOperationResult.Failed("电磁阀输出回读与指令不一致。");
            if (state.Extended == extend && state.Retracted == !extend)
            {
                return MotionOperationResult.Ok(extend ? "伸出到位。" : "缩回到位。");
            }

            var remaining = _timeout - elapsed.Elapsed;
            // 超时时保留现场输出，由操作人员排查气路和传感器，避免自动反向引发额外动作。
            if (remaining <= TimeSpan.Zero)
            {
                return MotionOperationResult.Failed(extend ? "伸出到位检测超时。" : "缩回到位检测超时。");
            }
            await Task.Delay(remaining < FeedbackInterval ? remaining : FeedbackInterval, token).ConfigureAwait(false);
            await manager.RefreshRuntimeDataAsync(token).ConfigureAwait(false);
        }
    }

    private static string? CheckFeedback(MotionRuntimeSnapshot snapshot, (bool? Extended, bool? Retracted, bool? Output) state)
    {
        if (snapshot.EmergencyStopActive) return "急停保持中，电磁阀操作已中止。";
        if (!state.Extended.HasValue || !state.Retracted.HasValue || !state.Output.HasValue)
        {
            return "电磁阀输出或到位输入未确认，请检查运行时 IO 映射。";
        }
        return state.Extended == true && state.Retracted == true ? "伸出和缩回到位信号同时有效，请检查接线。" : null;
    }

    private static bool? ReadPoint(IReadOnlyList<DigitalIoRuntimeState> points, IoPoint binding, DigitalIoDirection direction)
    {
        DigitalIoRuntimeState? match = null;
        foreach (var point in points)
        {
            if (point.Direction != direction || !string.Equals(point.PointId, binding.Id, StringComparison.OrdinalIgnoreCase)) continue;
            // 输出按编号路由。即使有一条控制器匹配，编号重复也不能安全下发。
            if (match is not null || !string.Equals(point.ControllerId, binding.ControllerId, StringComparison.OrdinalIgnoreCase)) return null;
            match = point;
        }
        return match is null ? null : match.Value != binding.Reverse;
    }
}
