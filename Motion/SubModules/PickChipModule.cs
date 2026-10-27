using Motion.Abstractions;

namespace Motion.SubModules;

/// <summary>副塔模块下的挑料二级模块。</summary>
public class PickChipModule : ModuleBase
{
    /// <summary>初始化自身集合中的模块，再启动本模块循环线程；重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
