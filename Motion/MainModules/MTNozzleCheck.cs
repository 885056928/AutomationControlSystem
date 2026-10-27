using Motion.Abstractions;

namespace Motion.MainModules;

/// <summary>主塔吸嘴检测一级模块。</summary>
public class MTNozzleCheck : ModuleBase
{
    /// <summary>初始化自身集合中的模块，再启动本模块循环线程；重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
