using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.SubModules;

/// <summary>一种上下料模式，按请求只触发对应的上料或下料子流程。</summary>
internal sealed class WaferHandlingModule : ModuleGroup
{
    private bool IsManual => Name == ModuleNames.WaferManualModule;
    private string LoadName => IsManual ? ModuleNames.ManualLoad : ModuleNames.AutomaticLoad;
    private string UnloadName => IsManual ? ModuleNames.ManualUnload : ModuleNames.AutomaticUnload;

    protected override void ConfigureChildren(ModuleCollection? common)
    {
        AddChild<StationModule>(common, LoadName);
        AddChild<StationModule>(common, UnloadName);
    }

    public override bool SupportsPhaseTest(ModuleState state) =>
        state is ModuleState.Homing or ModuleState.Loading or ModuleState.Unloading;

    protected override bool ExecuteLoopAction(ModuleState state, CancellationToken token)
    {
        return state switch
        {
            ModuleState.Loading => ExecuteChildrenPhase(state, ModuleState.LoadingCompleted, token, Name, new[] { Modules[LoadName] }),
            ModuleState.Unloading => ExecuteChildrenPhase(state, ModuleState.UnloadingCompleted, token, Name, new[] { Modules[UnloadName] }),
            _ => base.ExecuteLoopAction(state, token)
        };
    }
}
