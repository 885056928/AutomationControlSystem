using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.MainModules;

public class NozzleCheckModule : StartupCheckGroup
{
    protected override void ConfigureChildren(ModuleCollection? common)
    {
        AddChild<MTNozzleCheck>(common, ModuleNames.MTNozzleCheck);
        AddChild<FTNozzleCheck>(common, ModuleNames.FTNozzleCheck);
    }
}
