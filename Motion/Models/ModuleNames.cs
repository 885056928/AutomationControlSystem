namespace Motion.Models;

/// <summary>设备业务模块的名称常量，值与模块类名一致。</summary>
public static class ModuleNames
{
    /// <summary>设备主模块，提供整机初始化、回零及旋转中的流程入口。</summary>
    public const string MainModule = nameof(MainModules.MainModule);

    /// <summary>校正子模块。</summary>
    public const string AlignerChipModule = nameof(SubModules.AlignerChipModule);

    /// <summary>SD5S 模块下的编带二级模块。</summary>
    public const string BraidModule = nameof(SubModules.BraidModule);

    /// <summary>SD5S 模块下的清料二级模块。</summary>
    public const string ClearModule = nameof(SubModules.ClearModule);

    /// <summary>编带模块下的切带三级模块。</summary>
    public const string CutBraidModule = nameof(SubModules.CutBraidModule);

    /// <summary>调试一级模块。</summary>
    public const string DebugModule = nameof(MainModules.DebugModule);

    /// <summary>编带模块下的放料三级模块。</summary>
    public const string DropChipModule = nameof(SubModules.DropChipModule);

    /// <summary>副塔测高一级模块。</summary>
    public const string FTMeasureHigh = nameof(MainModules.FTMeasureHigh);

    /// <summary>副塔吸嘴检测一级模块。</summary>
    public const string FTNozzleCheck = nameof(MainModules.FTNozzleCheck);

    /// <summary>副塔一级模块，所属子模块为挑料和正面检测。</summary>
    public const string FlipperModule = nameof(MainModules.FlipperModule);

    /// <summary>副塔向主塔交接子模块。</summary>
    public const string FlipperToMainModule = nameof(SubModules.FlipperToMainModule);

    /// <summary>副塔模块下的正面检测二级模块。</summary>
    public const string IDBModule = nameof(SubModules.IDBModule);

    /// <summary>编带模块下的放卷三级模块。</summary>
    public const string LoadBraid = nameof(SubModules.LoadBraid);

    /// <summary>主塔测高一级模块。</summary>
    public const string MTMeasureHigh = nameof(MainModules.MTMeasureHigh);

    /// <summary>主塔吸嘴检测一级模块。</summary>
    public const string MTNozzleCheck = nameof(MainModules.MTNozzleCheck);

    /// <summary>主塔模块下的主塔向副塔交接二级模块。</summary>
    public const string MainToFlipperModule = nameof(SubModules.MainToFlipperModule);

    /// <summary>主塔一级模块，所属子模块为主塔向副塔交接。</summary>
    public const string MainTowerModule = nameof(MainModules.MainTowerModule);

    /// <summary>硬件一级模块。</summary>
    public const string MonitorModule = nameof(MainModules.MonitorModule);

    /// <summary>编带模块下的背面检测三级模块。</summary>
    public const string PDBModule = nameof(SubModules.PDBModule);

    /// <summary>副塔模块下的挑料二级模块。</summary>
    public const string PickChipModule = nameof(SubModules.PickChipModule);

    /// <summary>SD5S 子模块，所属子模块为编带和清料。</summary>
    public const string SD5SModule = nameof(SubModules.SD5SModule);

    /// <summary>编带模块下的封合检测三级模块。</summary>
    public const string SDBModule = nameof(SubModules.SDBModule);

    /// <summary>编带模块下的封合三级模块。</summary>
    public const string SealingFilm = nameof(SubModules.SealingFilm);

    /// <summary>编带模块下的收卷三级模块。</summary>
    public const string UnLoadBraid = nameof(SubModules.UnLoadBraid);

    /// <summary>上下料一级模块。</summary>
    public const string WaferLoadUnLoad = nameof(MainModules.WaferLoadUnLoad);
}
