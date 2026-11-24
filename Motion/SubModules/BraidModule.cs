using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.SubModules;

/// <summary>复用七个编带工位的阶段调度。两条生产线使用各自的模块实例和查找标识。</summary>
public class BraidModule : ModuleGroup
{
    protected override void ConfigureChildren(ModuleCollection? common)
    {
        var isReel = Name is ModuleNames.TableReelModule1 or ModuleNames.TableReelModule2;
        AddChild<DropChipModule>(common, isReel ? Name + ".DropModule" : ModuleNames.DropChipModule);
        AddChild<PDBModule>(common, isReel ? Name + ".PocketBackVision" : ModuleNames.PDBModule);
        AddChild<SealingFilm>(common, isReel ? Name + ".SealingFilmModule" : ModuleNames.SealingFilm);
        AddChild<SDBModule>(common, isReel ? Name + ".SealingVision" : ModuleNames.SDBModule);
        AddChild<CutBraidModule>(common, isReel ? Name + ".CutModule" : ModuleNames.CutBraidModule);
        AddChild<LoadBraid>(common, isReel ? Name + ".LoadBraidModule" : ModuleNames.LoadBraid);
        AddChild<UnLoadBraid>(common, isReel ? Name + ".UnLoadBraidModule" : ModuleNames.UnLoadBraid);
    }
}
