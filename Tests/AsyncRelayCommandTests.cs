using Common.Mvvm;

namespace Tests;

public sealed class AsyncRelayCommandTests
{
    [Fact]
    public async Task Command_TracksTaskRejectsDuplicatesAndRecoversAfterFailure()
    {
        var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        Exception? error = null;
        var command = new AsyncRelayCommand(async _ => { count++; await signal.Task; throw new InvalidOperationException("failed"); }, null, ex => error = ex);
        var task = command.ExecuteAsync(null);
        Assert.True(command.IsExecuting);
        await command.ExecuteAsync(null);
        Assert.Equal(1, count);
        signal.SetResult();
        await task;
        Assert.IsType<InvalidOperationException>(error);
        Assert.False(command.IsExecuting);
        Assert.True(command.CanExecute(null));
    }
}
