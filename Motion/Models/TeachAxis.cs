namespace Motion.Models;

/// <summary>示教点保存时绑定的轴身份，用于与运行时轴逐项核对。</summary>
public sealed record TeachAxis(string AxisName, int AxisNo, string ControllerId);
