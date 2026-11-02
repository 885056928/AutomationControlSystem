using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Motion.SubModules;

namespace Motion.MainModules;

/// <summary>主塔一级模块，统一调度交接、校正、SD5S、编带和清料五个子模块。</summary>
public class MainTowerModule : ModuleBase
{
    /// <summary>只登记共享子模块，不启动线程；供整机初始化保持原有启动顺序。</summary>
    public void RegisterModules(ModuleCollection modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        RegisterModule<MainToFlipperModule>(modules, ModuleNames.MainToFlipperModule);
        RegisterModule<AlignerChipModule>(modules, ModuleNames.AlignerChipModule);
        RegisterModule<SD5SModule>(modules, ModuleNames.SD5SModule);
        RegisterModule<BraidModule>(modules, ModuleNames.BraidModule).RegisterModules(modules);
        RegisterModule<ClearModule>(modules, ModuleNames.ClearModule);
    }

    /// <summary>登记到公共与私有集合后，依次初始化子模块及主塔本身。</summary>
    public void Initialize(ModuleCollection modules)
    {
        RegisterModules(modules);
        Initialize();
    }

    /// <summary>独立使用时补齐五个子模块，整机使用时复用已登记的公共实例，重复初始化不重置生产进度。</summary>
    public override void Initialize()
    {
        Modules.AddIfMissing<MainToFlipperModule>(ModuleNames.MainToFlipperModule);
        Modules.AddIfMissing<AlignerChipModule>(ModuleNames.AlignerChipModule);
        Modules.AddIfMissing<SD5SModule>(ModuleNames.SD5SModule);
        Modules.AddIfMissing<BraidModule>(ModuleNames.BraidModule);
        Modules.AddIfMissing<ClearModule>(ModuleNames.ClearModule);
        base.Initialize();
    }

    /// <summary>下发五个子模块本次回零请求，全部真实回零完成才报告主塔回零完成。</summary>
    protected override bool ExecuteHome(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.Homing, ModuleState.HomingCompleted, cancellationToken, "主塔");
    }

    /// <summary>等待五个子模块完成本次旋转前动作，才允许主模块进入旋转中。</summary>
    protected override bool ExecuteBeforeRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted, cancellationToken, "主塔");
    }

    /// <summary>等待五个子模块完成本次旋转中动作，不在主塔线程直接执行子模块设备指令。</summary>
    protected override bool ExecuteRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.Rotating, ModuleState.RotationCompleted, cancellationToken, "主塔");
    }

    /// <summary>等待五个子模块完成本次旋转后动作，包含生产首轮仅执行旋转后的情况。</summary>
    protected override bool ExecuteAfterRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted, cancellationToken, "主塔");
    }

    /// <summary>结束生产或检查失败进入空闲时清除旧等待记录，避免下一次启动沿用上轮基线。</summary>
    protected override bool ExecuteIdle(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ClearChildrenPhase();
        return base.ExecuteIdle(cancellationToken);
    }

}
