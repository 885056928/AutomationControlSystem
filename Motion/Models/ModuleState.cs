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
    AfterRotationCompleted,
    /// <summary>上料中。</summary>
    Loading,
    /// <summary>上料完成。</summary>
    LoadingCompleted,
    /// <summary>下料中。</summary>
    Unloading,
    /// <summary>下料完成。</summary>
    UnloadingCompleted
}
