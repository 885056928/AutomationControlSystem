using System.Diagnostics;
using System.Text.Json;

namespace Hardware.Diagnostics;

/// <summary>固定确认时的两点绝对运动参数，一次往复为起点→终点→起点。</summary>
public sealed record AxisReciprocationRequest(uint Axis, string StartJson, string EndJson, int Cycles, double SegmentTimeoutSeconds);

/// <summary>通过硬件会话串行执行两点往复，不直接访问厂商 SDK。</summary>
public static class AxisReciprocation
{
    // 与页面提示一致，单位沿用控制器轴配置；不改写控制器自身的到位窗口。
    private const double PositionTolerance = 0.01;
    private static readonly TimeSpan StatePollInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan SnapshotInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>逐段等待实际到位；取消、超时和故障后停止轴，不再下发下一段。</summary>
    public static string Run(YkDiagnosticSession session, AxisReciprocationRequest request, CancellationToken cancellation, IProgress<string>? progress = null)
    {
        if (request.Cycles <= 0 || !double.IsFinite(request.SegmentTimeoutSeconds) || request.SegmentTimeoutSeconds <= 0)
            throw new ArgumentException("往复次数和单段超时必须大于零。");
        var command = session.Commands.Single(item => item.Key == "Axis.MoveAbsoluteEx");
        double ReadTarget(string json)
        {
            command.ValidateParameters(json);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var target = root.GetProperty("config").GetProperty("position").GetDouble();
            if (root.GetProperty("axisIndex").GetUInt32() != request.Axis || !double.IsFinite(target))
                throw new ArgumentException("往复运动目标轴或位置无效。");
            return target;
        }
        var start = ReadTarget(request.StartJson);
        var end = ReadTarget(request.EndJson);
        if (start == end) throw new ArgumentException("往复起点和终点不能相同。");
        var axisJson = JsonSerializer.Serialize(new { axisIndex = request.Axis });
        var started = false;
        var completed = 0;
        try
        {
            MoveAndWait(request.StartJson, start);
            for (var cycle = 0; cycle < request.Cycles; cycle++)
            {
                MoveAndWait(request.EndJson, end);
                MoveAndWait(request.StartJson, start);
                completed++;
            }
            return $"往复运动完成：轴 {request.Axis}，共 {completed} 次。";
        }
        catch (Exception error)
        {
            if (started)
            {
                try
                {
                    session.StopAxis(request.Axis);
                }
                catch (Exception stopError)
                {
                    throw new AggregateException("往复运动中止且停止轴失败。", error, stopError);
                }
            }
            if (error is OperationCanceledException && cancellation.IsCancellationRequested)
                return $"往复运动已取消，完成 {completed} 次；{(started ? "停止指令已发送。" : "未下发运动。")}";
            throw;
        }

        void MoveAndWait(string json, double target)
        {
            cancellation.ThrowIfCancellationRequested();
            CheckStatus();
            cancellation.ThrowIfCancellationRequested();
            // 调用失败也可能已到达控制器，因此进入调用前就标记需要停止。
            started = true;
            session.Execute(command.Key, json);
            var elapsed = Stopwatch.StartNew();
            var nextProgress = TimeSpan.Zero;
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                var status = CheckStatus();
                var actual = JsonSerializer.Deserialize<double>(session.Execute("Axis.ReadAxisActualPosition", axisJson));
                if (!double.IsFinite(actual)) throw new InvalidOperationException("实际位置无效，已终止往复运动。");
                var arrived = status.GetProperty("active").GetUInt32() == 0
                    && Signal(status, "done") && Math.Abs(actual - target) <= PositionTolerance;
                if (elapsed.Elapsed >= nextProgress || arrived)
                {
                    var planned = JsonSerializer.Deserialize<double>(session.Execute("Axis.ReadAxisCommandPosition", axisJson));
                    if (!double.IsFinite(planned)) throw new InvalidOperationException("理论位置无效。");
                    progress?.Report(JsonSerializer.Serialize(new { commandPosition = planned, actualPosition = actual, status }));
                    nextProgress = elapsed.Elapsed + SnapshotInterval;
                }
                cancellation.ThrowIfCancellationRequested();
                if (arrived) return;
                if (elapsed.Elapsed.TotalSeconds >= request.SegmentTimeoutSeconds)
                    throw new TimeoutException($"轴 {request.Axis} 到位置 {target} 超时，已终止往复运动。");
                // 50ms 是状态查询间隔；完成条件始终来自控制器状态及实际位置。
                if (cancellation.WaitHandle.WaitOne(StatePollInterval)) cancellation.ThrowIfCancellationRequested();
            }
        }

        JsonElement CheckStatus()
        {
            var status = JsonSerializer.Deserialize<JsonElement>(session.Execute("Axis.ReadAxisStatusBase", axisJson));
            if (!Signal(status, "power_on") || Signal(status, "offline")
                || status.GetProperty("warnning").GetUInt32() != 0
                || status.GetProperty("soft_emg").GetUInt32() != 0 || status.GetProperty("hard_emg").GetUInt32() != 0)
                throw new InvalidOperationException("轴未使能、离线、急停或存在报警，已终止往复运动。");
            return status;
        }
    }

    /// <summary>接受 SDK 的枚举字符串或数字编码；状态缺失时拒绝继续运动。</summary>
    private static bool Signal(JsonElement status, string name)
    {
        var value = status.GetProperty(name);
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() switch
            {
                "YKE_TRUE" => true,
                "YKE_FALSE" => false,
                _ => throw new InvalidOperationException("轴状态无效：" + name)
            },
            JsonValueKind.Number => value.GetInt32() switch
            {
                1 => true,
                0 => false,
                _ => throw new InvalidOperationException("轴状态无效：" + name)
            },
            _ => throw new InvalidOperationException("轴状态无效：" + name)
        };
    }
}
