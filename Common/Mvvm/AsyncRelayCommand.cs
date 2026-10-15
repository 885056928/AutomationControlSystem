using System.Windows.Input;

namespace Common.Mvvm;

/// <summary>保存可等待的命令任务，禁止重复提交并在命令边界报告异步异常。</summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<object?, Task> _execute;
    private readonly Predicate<object?>? _canExecute;
    private readonly Action<Exception> _onError;
    public AsyncRelayCommand(Func<object?, Task> execute, Predicate<object?>? canExecute, Action<Exception> onError)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _onError = onError ?? throw new ArgumentNullException(nameof(onError));
    }
    public bool IsExecuting { get; private set; }
    public Task? ExecutionTask { get; private set; }
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => !IsExecuting && (_canExecute?.Invoke(parameter) ?? true);
    public void Execute(object? parameter) => ExecutionTask = ExecuteAsync(parameter);
    public async Task ExecuteAsync(object? parameter)
    {
        if (!CanExecute(parameter)) return;
        IsExecuting = true;
        RaiseCanExecuteChanged();
        try { await _execute(parameter); }
        catch (Exception exception) { _onError(exception); }
        finally { IsExecuting = false; RaiseCanExecuteChanged(); }
    }
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
