using Motion.Abstractions;

namespace Motion.SubModules;

/// <summary>主塔模块下的主塔向副塔交接二级模块。</summary>
public class MainToFlipperModule : ModuleBase
{
    /// <summary>初始化本模块并启动独立循环线程，重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
