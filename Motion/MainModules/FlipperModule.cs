using Motion.Abstractions;

namespace Motion.MainModules;

/// <summary>副塔一级模块，所属子模块为挑料和正面检测。</summary>
public class FlipperModule : ModuleBase
{
    /// <summary>初始化自身集合中的模块，再启动本模块循环线程；重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
