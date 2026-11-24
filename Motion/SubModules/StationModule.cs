using Motion.Abstractions;
using Motion.Models;

namespace Motion.SubModules;

/// <summary>示意图中尚未接入现场指令的工位，沿用模块基类的空阶段行为。</summary>
internal sealed class StationModule : ModuleBase
{
    protected override bool ExecuteLoopAction(ModuleState state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // 上下料工位保留独立阶段入口，接入现场动作后以设备完成信号为准。
        return state is ModuleState.Loading or ModuleState.Unloading || base.ExecuteLoopAction(state, token);
    }
}
