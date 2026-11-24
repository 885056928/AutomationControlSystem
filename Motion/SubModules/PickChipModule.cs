using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.SubModules;

public class PickChipModule : ModuleGroup
{
    protected override void ConfigureChildren(ModuleCollection? common)
    {
        AddChild<StationModule>(common, ModuleNames.WaferStageMove);
        AddChild<StationModule>(common, ModuleNames.WaferMapPathPlanning);
        AddChild<StationModule>(common, ModuleNames.NozzlePick);
        AddChild<StationModule>(common, ModuleNames.EjectorPinPush);
    }
}
