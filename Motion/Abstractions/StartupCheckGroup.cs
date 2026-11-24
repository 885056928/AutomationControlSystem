using Motion.Models;

namespace Motion.Abstractions;

/// <summary>整机启动检查失败时报告原始原因，由主模块结束生产流程。</summary>
public abstract class StartupCheckGroup : ModuleGroup
{
    private Exception? _checkError;
    internal Exception? CheckError => Volatile.Read(ref _checkError);

    /// <summary>只在新一轮启动边界重试故障子模块，避免检查进行中重复启动。</summary>
    internal void PrepareCheck()
    {
        foreach (var child in Modules.Values)
        {
            if (!child.IsRunning && child.LastException is not null) child.Initialize();
        }
        Volatile.Write(ref _checkError, null);
    }

    protected override bool ExecuteRotation(CancellationToken token)
    {
        if (CheckError is not null) return false;
        try
        {
            return base.ExecuteRotation(token);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // 检查失败由上层处理。检查组保持运行，等待主模块请求空闲或下一次人工启动。
            Volatile.Write(ref _checkError, error);
            return false;
        }
    }

    protected override bool ExecutePhaseTest(ModuleState state, CancellationToken token)
    {
        // 单独测试时沿用模块测试的异常与停止语义，避免错误停在生产检查等待中。
        return state == ModuleState.Rotating ? base.ExecuteRotation(token) : base.ExecutePhaseTest(state, token);
    }
}
