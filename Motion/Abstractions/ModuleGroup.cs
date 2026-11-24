using Motion.Models;
using Motion.Services;

namespace Motion.Abstractions;

/// <summary>由多个独立线程组成的工位组。组只调度阶段，由子模块实现设备动作。</summary>
public abstract class ModuleGroup : ModuleBase
{
    public void RegisterModules(ModuleCollection modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        ConfigureChildren(modules);
    }

    public void Initialize(ModuleCollection modules)
    {
        RegisterModules(modules);
        Initialize();
    }

    public override void Initialize()
    {
        ConfigureChildren(null);
        base.Initialize();
    }

    protected abstract void ConfigureChildren(ModuleCollection? common);

    /// <summary>生产注册时共享实例，独立初始化时只补齐私有集合。</summary>
    protected void AddChild<TModule>(ModuleCollection? common, string name) where TModule : ModuleBase, new()
    {
        if (common is null)
        {
            ShareDevicesWith(Modules.AddIfMissing<TModule>(name));
            return;
        }

        if (RegisterModule<TModule>(common, name) is ModuleGroup group)
        {
            group.RegisterModules(common);
        }
    }

    protected override bool ExecuteHome(CancellationToken token) =>
        ExecuteChildrenPhase(ModuleState.Homing, ModuleState.HomingCompleted, token, Name);

    protected override bool ExecuteBeforeRotation(CancellationToken token) =>
        ExecuteChildrenPhase(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted, token, Name);

    protected override bool ExecuteRotation(CancellationToken token) =>
        ExecuteChildrenPhase(ModuleState.Rotating, ModuleState.RotationCompleted, token, Name);

    protected override bool ExecuteAfterRotation(CancellationToken token) =>
        ExecuteChildrenPhase(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted, token, Name);

    protected override bool ExecuteIdle(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ClearChildrenPhase();
        return base.ExecuteIdle(token);
    }
}
