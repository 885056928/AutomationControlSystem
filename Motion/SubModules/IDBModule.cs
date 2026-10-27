using Motion.Abstractions;

namespace Motion.SubModules;

/// <summary>副塔模块下的正面检测二级模块。</summary>
public class IDBModule : ModuleBase
{
    /// <summary>初始化本模块并启动独立循环线程，重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
