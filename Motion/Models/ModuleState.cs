namespace Motion.Models;

/// <summary>设备模块的执行阶段及对应完成状态；完成状态等待外部请求下一阶段。</summary>
public enum ModuleState
{
    /// <summary>空闲。</summary>
    Idle,
    /// <summary>空闲完成。</summary>
    IdleCompleted,
    /// <summary>回零中。</summary>
    Homing,
    /// <summary>回零完成。</summary>
    HomingCompleted,
    /// <summary>旋转前。</summary>
    BeforeRotation,
    /// <summary>旋转前完成。</summary>
    BeforeRotationCompleted,
    /// <summary>旋转中。</summary>
    Rotating,
    /// <summary>旋转中完成。</summary>
    RotationCompleted,
    /// <summary>旋转后。</summary>
    AfterRotation,
    /// <summary>旋转后完成。</summary>
    AfterRotationCompleted
}
