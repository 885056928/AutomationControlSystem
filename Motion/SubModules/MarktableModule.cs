using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.SubModules;

public class MarktableModule : ModuleGroup
{
    protected override void ConfigureChildren(ModuleCollection? common)
    {
        AddChild<StationModule>(common, ModuleNames.MarktableBeforeVision);
        AddChild<StationModule>(common, ModuleNames.LaserModule);
        AddChild<StationModule>(common, ModuleNames.MarktableAfterVision);
    }
}
