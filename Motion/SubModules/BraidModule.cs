using Motion.Abstractions;

namespace Motion.SubModules;

/// <summary>SD5S 模块下的编带二级模块。</summary>
public class BraidModule : ModuleBase
{
    /// <summary>初始化本模块并启动独立循环线程，重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
