using Motion.Abstractions;

namespace Motion.SubModules;

/// <summary>SD5S 模块下的清料二级模块。</summary>
public class ClearModule : ModuleBase
{
    /// <summary>初始化自身集合中的模块，再启动本模块循环线程；重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
