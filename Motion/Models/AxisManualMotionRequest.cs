using Hardware.Models;

namespace Motion.Models;

public enum AxisManualMotionMode { Home, Relative, Absolute, Jog }

/// <summary>固定一次触发时的逻辑轴、位置和参数，避免异步执行期间读取页面草稿或另一根轴。</summary>
public sealed record AxisManualMotionRequest(string AxisId, AxisManualMotionMode Mode, decimal Position = 0,
    bool Negative = false, AxisMotionParameters? Motion = null, AxisHomeParameters? Home = null)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(AxisId) || !Enum.IsDefined(Mode)) throw new ArgumentException("轴或运动类型无效。");
        if (Mode == AxisManualMotionMode.Home) (Home ?? new()).Validate();
        else (Motion ?? new()).Validate();
    }
}
