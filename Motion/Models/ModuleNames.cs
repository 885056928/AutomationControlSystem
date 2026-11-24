namespace Motion.Models;

/// <summary>设备业务模块的注册标识，允许同一类型按工位分别注册。</summary>
public static class ModuleNames
{
    public const string MarktableBeforeVision = nameof(MarktableBeforeVision);
    public const string LaserModule = nameof(LaserModule);
    public const string MarktableAfterVision = nameof(MarktableAfterVision);
    public const string WaferStageMove = nameof(WaferStageMove);
    public const string WaferMapPathPlanning = nameof(WaferMapPathPlanning);
    public const string NozzlePick = nameof(NozzlePick);
    public const string EjectorPinPush = nameof(EjectorPinPush);
    public const string FlipperCleanModule = nameof(FlipperCleanModule);
    public const string DetapeModule = nameof(DetapeModule);
    public const string BumpAlignerModule1 = nameof(BumpAlignerModule1);
    public const string AlignerModule1 = nameof(AlignerModule1);
    public const string TestModule1 = nameof(TestModule1);
    public const string TestModule2 = nameof(TestModule2);
    public const string MarktableModule = nameof(MarktableModule);
    public const string BumpAlignerModule2 = nameof(BumpAlignerModule2);
    public const string AlignerModule2 = nameof(AlignerModule2);
    public const string BumpVisionModule = nameof(BumpVisionModule);
    public const string SideWall1 = nameof(SideWall1);
    public const string SideWall2 = nameof(SideWall2);
    public const string TableReelModule1 = nameof(TableReelModule1);
    public const string TableReelModule2 = nameof(TableReelModule2);
    public const string MeasureHighModule = nameof(MeasureHighModule);
    public const string NozzleCheckModule = nameof(NozzleCheckModule);
    public const string WaferAutomaticModule = nameof(WaferAutomaticModule);
    public const string WaferManualModule = nameof(WaferManualModule);
    public const string AutomaticLoad = nameof(AutomaticLoad);
    public const string AutomaticUnload = nameof(AutomaticUnload);
    public const string ManualLoad = nameof(ManualLoad);
    public const string ManualUnload = nameof(ManualUnload);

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
