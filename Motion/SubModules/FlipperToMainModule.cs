using Motion.Abstractions;

namespace Motion.SubModules;

/// <summary>副塔向主塔交接子模块。</summary>
public class FlipperToMainModule : ModuleBase
{
    /// <summary>初始化本模块并启动独立循环线程，重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
