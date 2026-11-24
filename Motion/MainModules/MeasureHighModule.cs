using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.MainModules;

public class MeasureHighModule : StartupCheckGroup
{
    protected override void ConfigureChildren(ModuleCollection? common)
    {
        AddChild<FTMeasureHigh>(common, ModuleNames.FTMeasureHigh);
        AddChild<MTMeasureHigh>(common, ModuleNames.MTMeasureHigh);
    }
}
