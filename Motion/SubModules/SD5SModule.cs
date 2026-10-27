using Motion.Abstractions;

namespace Motion.SubModules;

/// <summary>SD5S 子模块，所属子模块为编带和清料。</summary>
public class SD5SModule : ModuleBase
{
    /// <summary>初始化自身集合中的模块，再启动本模块循环线程；重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        base.Initialize();
    }
}
