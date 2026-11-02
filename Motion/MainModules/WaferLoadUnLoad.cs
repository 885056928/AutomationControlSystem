using Motion.Abstractions;
using Motion.Models;

namespace Motion.MainModules;

/// <summary>上下料一级模块。</summary>
public class WaferLoadUnLoad : ModuleBase
{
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

    /// <summary>上料空流程默认完成，具体设备实现应在实际上料完成后返回 true。</summary>
    protected virtual bool ExecuteLoad(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>下料空流程默认完成，具体设备实现应在实际下料完成后返回 true。</summary>
    protected virtual bool ExecuteUnload(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>初始化自身集合中的模块，再启动本模块循环线程；重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
