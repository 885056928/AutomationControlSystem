using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Motion.SubModules;

namespace Motion.MainModules;

/// <summary>上下料一级模块。</summary>
public class WaferLoadUnLoad : ModuleGroup
{
    protected override void ConfigureChildren(ModuleCollection? common)
    {
        AddChild<WaferHandlingModule>(common, ModuleNames.WaferAutomaticModule);
        AddChild<WaferHandlingModule>(common, ModuleNames.WaferManualModule);
    }

    /// <summary>分别派发上料和下料，未完成时在本模块循环中继续执行，不在主模块线程直接操作设备。</summary>
    protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
    {
        return state switch
        {
            ModuleState.Loading => ExecuteLoad(cancellationToken),
            ModuleState.Unloading => ExecuteUnload(cancellationToken),
            _ => base.ExecuteLoopAction(state, cancellationToken)
        };
    }

    /// <summary>整机生产只触发自动上料，手动上料由独立测试入口触发。</summary>
    protected virtual bool ExecuteLoad(CancellationToken cancellationToken)
    {
        return ExecuteAutomaticPhase(ModuleState.Loading, ModuleState.LoadingCompleted, cancellationToken);
    }

    /// <summary>正常结束生产时执行自动下料。</summary>
    protected virtual bool ExecuteUnload(CancellationToken cancellationToken)
    {
        return ExecuteAutomaticPhase(ModuleState.Unloading, ModuleState.UnloadingCompleted, cancellationToken);
    }

    private bool ExecuteAutomaticPhase(ModuleState requested, ModuleState completed, CancellationToken token)
    {
        return ExecuteChildrenPhase(requested, completed, token, Name, new[] { Modules[ModuleNames.WaferAutomaticModule] });
    }
}
