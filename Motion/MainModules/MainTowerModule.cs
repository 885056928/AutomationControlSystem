using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Motion.SubModules;

namespace Motion.MainModules;

public class MainTowerModule : ModuleGroup
{
    protected override void ConfigureChildren(ModuleCollection? common)
    {
        AddChild<MainToFlipperModule>(common, ModuleNames.MainToFlipperModule);
        AddChild<StationModule>(common, ModuleNames.DetapeModule);
        AddChild<AlignerChipModule>(common, ModuleNames.BumpAlignerModule1);
        AddChild<StationModule>(common, ModuleNames.AlignerModule1);
        AddChild<StationModule>(common, ModuleNames.TestModule1);
        AddChild<StationModule>(common, ModuleNames.TestModule2);
        AddChild<MarktableModule>(common, ModuleNames.MarktableModule);
        AddChild<AlignerChipModule>(common, ModuleNames.BumpAlignerModule2);
        AddChild<StationModule>(common, ModuleNames.AlignerModule2);
        AddChild<StationModule>(common, ModuleNames.BumpVisionModule);
        AddChild<StationModule>(common, ModuleNames.SideWall1);
        AddChild<StationModule>(common, ModuleNames.SideWall2);
        AddChild<BraidModule>(common, ModuleNames.TableReelModule1);
        AddChild<BraidModule>(common, ModuleNames.TableReelModule2);
        AddChild<ClearModule>(common, ModuleNames.ClearModule);
    }
}
