using Motion.Abstractions;

namespace Motion.Models;

/// <summary>一个已配置的控制器及其逻辑轴、可写输出归属；同一标识只注册一次。</summary>
public sealed record MotionControllerRegistration(string ControllerId, IMotionController Controller,
    IReadOnlyList<string> AxisIds, IReadOnlyList<string> OutputIds);
