using Motion.Abstractions;

namespace Motion.SubModules;

/// <summary>编带模块下的收卷三级模块。</summary>
public class UnLoadBraid : ModuleBase
{
    /// <summary>初始化本模块并启动独立循环线程，重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
