using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Motion.SubModules;

namespace Motion.MainModules;

/// <summary>副塔一级模块，统一调度挑料、正面检测和副塔向主塔交接三个子模块。</summary>
public class FlipperModule : ModuleBase
{
    private ModuleState? _activePhase;
    private ModuleBase[]? _phaseChildren;
    private long[]? _completionBaseline;

    /// <summary>只登记共享子模块，不启动线程；供整机初始化保持原有启动顺序。</summary>
    public void RegisterModules(ModuleCollection modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        RegisterModule<PickChipModule>(modules, ModuleNames.PickChipModule);
        RegisterModule<IDBModule>(modules, ModuleNames.IDBModule);
        RegisterModule<FlipperToMainModule>(modules, ModuleNames.FlipperToMainModule);
    }

    /// <summary>登记到公共与私有集合后，依次初始化子模块及副塔本身。</summary>
    public void Initialize(ModuleCollection modules)
    {
        RegisterModules(modules);
        Initialize();
    }

    /// <summary>独立使用时补齐三个子模块，整机使用时复用已登记的公共实例，重复初始化不重置生产进度。</summary>
    public override void Initialize()
    {
        Modules.AddIfMissing<PickChipModule>(ModuleNames.PickChipModule);
        Modules.AddIfMissing<IDBModule>(ModuleNames.IDBModule);
        Modules.AddIfMissing<FlipperToMainModule>(ModuleNames.FlipperToMainModule);
        base.Initialize();
    }

    /// <summary>下发三个子模块本次回零请求，全部真实回零完成才报告副塔回零完成。</summary>
    protected override bool ExecuteHome(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.Homing, ModuleState.HomingCompleted, cancellationToken);
    }

    /// <summary>等待三个子模块完成本次旋转前动作，才允许主模块进入旋转中。</summary>
    protected override bool ExecuteBeforeRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted, cancellationToken);
    }

    /// <summary>等待三个子模块完成本次旋转中动作，不在副塔线程直接执行子模块设备指令。</summary>
    protected override bool ExecuteRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.Rotating, ModuleState.RotationCompleted, cancellationToken);
    }

    /// <summary>等待三个子模块完成本次旋转后动作，包含生产首轮仅执行旋转后的情况。</summary>
    protected override bool ExecuteAfterRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted, cancellationToken);
    }

    /// <summary>结束生产或检查失败进入空闲时清除旧等待记录，避免下一次启动沿用上轮基线。</summary>
    protected override bool ExecuteIdle(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ClearPhase();
        return base.ExecuteIdle(cancellationToken);
    }

    /// <summary>一次阶段只下发一次，各循环只读取完成结果，未完成返回 false 让出副塔线程。</summary>
    private bool ExecuteChildrenPhase(ModuleState requested, ModuleState completed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_activePhase != requested)
        {
            var children = Modules.Values.ToArray();
            foreach (var child in children) EnsureChildRunning(child);
            var baseline = children.Select(child => child.StateCompletionCount).ToArray();
            foreach (var child in children)
            {
                cancellationToken.ThrowIfCancellationRequested();
                child.ChangeState(requested);
            }
            // 固定本次参与实例与基线，旧完成状态不能代替本次动作，也不重复请求已完成的子模块。
            _activePhase = requested;
            _phaseChildren = children;
            _completionBaseline = baseline;
            return false;
        }
        // 先检查全部子模块，不能因为第一个尚未完成就漏掉后面子模块的停止或故障。
        foreach (var child in _phaseChildren!) EnsureChildRunning(child);
        for (var index = 0; index < _phaseChildren!.Length; index++)
        {
            var child = _phaseChildren[index];
            if (child.StateCompletionCount <= _completionBaseline![index] || child.State != completed) return false;
        }
        ClearPhase();
        return true;
    }

    private static void EnsureChildRunning(ModuleBase child)
    {
        if (!child.IsRunning)
            throw new InvalidOperationException($"副塔子模块 {child.Name} 已停止，当前流程无法继续。", child.LastException);
    }

    private void ClearPhase()
    {
        _activePhase = null;
        _phaseChildren = null;
        _completionBaseline = null;
    }
}
