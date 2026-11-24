using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Motion.SubModules;

namespace Motion.MainModules;

public class FlipperModule : ModuleGroup
{
    protected override void ConfigureChildren(ModuleCollection? common)
    {
        AddChild<PickChipModule>(common, ModuleNames.PickChipModule);
        AddChild<IDBModule>(common, ModuleNames.IDBModule);
        AddChild<FlipperToMainModule>(common, ModuleNames.FlipperToMainModule);
        AddChild<ClearModule>(common, ModuleNames.FlipperCleanModule);
    }
}
