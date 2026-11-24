using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using Common.Logging;
using Common.Mvvm;
using Common.Services;
using Language.Services;
using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Pages.Services;

namespace Pages.ViewModels;

/// <summary>测试当前会话中的真实模块实例，动作仍由模块自身线程执行。</summary>
public sealed class ModuleTestViewModel : ObservableObject, IDisposable
{
    public ModuleTestViewModel(ModuleCollection modules, IUserService users, Func<bool> canTest, ILogService? logService = null)
    {
        _users = users;
        _canTest = canTest;
        _logService = logService;
        Modules = new ReadOnlyCollection<ModuleBase>(modules.Values.ToList());
        ModuleRoots = BuildModuleTree();
        _selectedModule = ModuleRoots.FirstOrDefault()?.Module;
        if (_selectedModule is not null) SelectTreeNode(_selectedModule);
        TestCommand = new AsyncRelayCommand(ExecuteTestAsync, CanExecuteTest, ReportError);
        StopCommand = new RelayCommand(ExecuteStop, CanExecuteStop);
        ClearLogCommand = new RelayCommand(ExecuteClearLog);
        ExportLogCommand = new AsyncRelayCommand(
            ExecuteExportLogAsync,
            CanExecuteExportLog,
            ReportExportLogError);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += OnTick;
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性
    private const int MaximumLogEntries = 2000;
    private readonly IUserService _users;
    private readonly Func<bool> _canTest;
    private readonly ILogService? _logService;
    private readonly DispatcherTimer _timer;
    private readonly Queue<string> _logs = new();
    private readonly Dictionary<ModuleBase, ModuleTreeNode> _moduleNodes = new(ReferenceEqualityComparer.Instance);
    private ModuleTreeNode? _selectedNode;
    private ModuleBase? _selectedModule;
    private ModuleBase? _runningModule;
    private Task _activeTask = Task.CompletedTask;
    private bool _isBusy, _cancelRequested, _closing, _isActive;
    private string _feedbackKey = "ModuleTest_Ready";
    private string _error = string.Empty;
    private string _exportFeedback = string.Empty;
    public ReadOnlyCollection<ModuleBase> Modules { get; }
    public IReadOnlyList<ModuleTreeNode> ModuleRoots { get; }
    public ModuleBase? SelectedModule
    {
        get => _selectedModule;
        set
        {
            if (IsBusy || value is null || !Modules.Contains(value)) return;
            if (SetProperty(ref _selectedModule, value))
            {
                SelectTreeNode(value);
                OnPropertyChanged(nameof(ShowWaferTestControls));
                RefreshAccess();
            }
        }
    }
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanSelectModule));
                RefreshAccess();
            }
        }
    }
    public bool CanSelectModule => !IsBusy;
    public bool ShowWaferTestControls => SelectedModule?.SupportsPhaseTest(ModuleState.Loading) == true;
    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            if (value && !_closing) _timer.Start();
            else _timer.Stop();
            RefreshAccess();
        }
    }
    public string SelectedState => SelectedModule is null ? "—" : LanguageManager.GetString("ModuleTest_State_" + SelectedModule.State);
    public string ThreadStatus => LanguageManager.GetString(SelectedModule?.IsRunning == true ? "ModuleTest_ThreadRunning" : "ModuleTest_ThreadStopped");
    public string Feedback => LanguageManager.GetString(_feedbackKey) + _error;
    public string LogText => string.Join(Environment.NewLine, _logs);
    public string ExportFeedback { get => _exportFeedback; private set => SetProperty(ref _exportFeedback, value); }
    public Task ActiveTask => _activeTask;
    #endregion

    #region 命令
    public ICommand TestCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand ClearLogCommand { get; }
    public AsyncRelayCommand ExportLogCommand { get; }
    #endregion

    #region 方法
    /// <summary>根据实际父模块集合找出根节点，测试仍使用当前公共集合中的原实例。</summary>
    private IReadOnlyList<ModuleTreeNode> BuildModuleTree()
    {
        var registered = Modules.ToHashSet(ReferenceEqualityComparer.Instance);
        var childrenByModule = Modules.ToDictionary(module => module,
            module => module.Modules.Values.Where(registered.Contains).ToArray());
        var children = childrenByModule.Values.SelectMany(value => value).ToHashSet(ReferenceEqualityComparer.Instance);
        return Modules.Where(module => !children.Contains(module)).Select(module => BuildNode(module, null)).ToArray();

        ModuleTreeNode BuildNode(ModuleBase module, ModuleTreeNode? parent)
        {
            var node = new ModuleTreeNode(module, parent) { IsExpanded = parent is null };
            _moduleNodes.Add(module, node);
            node.Children = childrenByModule[module].Select(child => BuildNode(child, node)).ToArray();
            return node;
        }
    }

    /// <summary>程序切换选中模块时同步展开祖先，页面重新加载也能恢复到原选择。</summary>
    private void SelectTreeNode(ModuleBase module)
    {
        if (!_moduleNodes.TryGetValue(module, out var node)) return;
        if (_selectedNode is not null) _selectedNode.IsSelected = false;
        _selectedNode = node;
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            parent.IsExpanded = true;
        }
        node.IsSelected = true;
    }

    private bool CanExecuteTest(object? parameter)
    {
        return !_closing && !IsBusy && _users.HasPermission("ModuleTest") && _canTest()
            && SelectedModule?.CanTestPhase == true && TryGetPhase(parameter, out var phase)
            && SelectedModule.SupportsPhaseTest(phase);
    }

    private static bool TryGetPhase(object? parameter, out ModuleState phase)
    {
        return Enum.TryParse(parameter?.ToString(), out phase) &&
            phase is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                or ModuleState.Loading or ModuleState.Unloading;
    }

    private Task ExecuteTestAsync(object? parameter)
    {
        if (!CanExecuteTest(parameter) || !TryGetPhase(parameter, out var phase)) return Task.CompletedTask;
        _activeTask = RunTestAsync(SelectedModule!, phase);
        return _activeTask;
    }

    /// <summary>等待真实计数与完成状态，不使用延时猜测动作完成；停止后等待整个子树空闲再释放互斥。</summary>
    private async Task RunTestAsync(ModuleBase module, ModuleState phase)
    {
        _runningModule = module;
        _cancelRequested = false;
        IsBusy = true;
        var requested = false;
        try
        {
            var baseline = module.RequestPhaseTest(phase);
            requested = true;
            SetFeedback("ModuleTest_Running");
            AddLog("ModuleTest_LogStart", module, phase);
            var completed = phase switch
            {
                ModuleState.Homing => ModuleState.HomingCompleted,
                ModuleState.BeforeRotation => ModuleState.BeforeRotationCompleted,
                ModuleState.Rotating => ModuleState.RotationCompleted,
                ModuleState.Loading => ModuleState.LoadingCompleted,
                ModuleState.Unloading => ModuleState.UnloadingCompleted,
                _ => ModuleState.AfterRotationCompleted
            };
            while (true)
            {
                if (_closing) return;
                if (module.StateCompletionCount > baseline && module.State == completed)
                {
                    SetFeedback("ModuleTest_Completed");
                    AddLog("ModuleTest_LogCompleted", module, phase);
                    break;
                }
                if (!module.IsRunning) throw new InvalidOperationException($"{module.Name}: {module.LastException?.GetBaseException().Message ?? LanguageManager.GetString("ModuleTest_ThreadStopped")}", module.LastException);
                if (_cancelRequested && TreeIsIdle(module))
                {
                    SetFeedback("ModuleTest_Cancelled");
                    AddLog("ModuleTest_LogCancelled", module, phase);
                    break;
                }
                await Task.Delay(100);
            }
        }
        catch (Exception error)
        {
            if (requested)
            {
                module.CancelPhaseTest();
                // 父模块报错时仍可能有子模块正在返回，真实空闲前不能允许开始生产。
                while (!_closing && !TreeIsIdle(module)) await Task.Delay(100);
            }
            ReportError(error);
        }
        finally
        {
            _runningModule = null;
            IsBusy = false;
        }
    }

    private static bool TreeIsIdle(ModuleBase module) => module.IsIdle && module.Modules.Values.All(TreeIsIdle);

    private bool CanExecuteStop(object? parameter) => IsBusy && !_cancelRequested && !_closing;

    private void ExecuteStop(object? parameter)
    {
        if (!CanExecuteStop(parameter)) return;
        try
        {
            _cancelRequested = true;
            _runningModule?.CancelPhaseTest();
            SetFeedback("ModuleTest_Stopping");
            RefreshAccess();
        }
        catch (Exception error)
        {
            ReportError(error);
        }
    }

    private void ExecuteClearLog(object? parameter)
    {
        _logs.Clear();
        ExportFeedback = string.Empty;
        OnPropertyChanged(nameof(LogText));
        ExportLogCommand.RaiseCanExecuteChanged();
    }

    private bool CanExecuteExportLog(object? parameter) => !_closing && _logs.Count > 0 && _users.HasPermission("ModuleTest");

    /// <summary>导出选定保存位置时仍保留在当前窗口中的测试记录。</summary>
    private async Task ExecuteExportLogAsync(object? parameter)
    {
        var path = await MotionLogFile.ExportAsync(parameter as string, "ModuleTestLog", _logs);
        if (path is not null) ExportFeedback = LanguageManager.GetString("Motion_LogExported") + path;
    }

    private void ReportExportLogError(Exception error) =>
        ExportFeedback = LanguageManager.GetString("Motion_LogExportFailed") + error.Message;

    private void AddLog(string key, ModuleBase module, ModuleState phase)
    {
        var message = string.Format(CultureInfo.CurrentCulture, LanguageManager.GetString(key), module.Name,
            LanguageManager.GetString("ModuleTest_State_" + phase));
        AppendLog(message);
        _logService?.Operation(message, "ModuleTest");
    }

    private void AppendLog(string message)
    {
        if (_logs.Count >= MaximumLogEntries) _logs.Dequeue();
        _logs.Enqueue($"{DateTime.Now:HH:mm:ss.fff}  {message}");
        OnPropertyChanged(nameof(LogText));
        ExportLogCommand.RaiseCanExecuteChanged();
    }

    private void ReportError(Exception error)
    {
        if (_closing) return;
        _error = error.Message;
        _feedbackKey = "ModuleTest_Failed";
        OnPropertyChanged(nameof(Feedback));
        AppendLog(Feedback);
        _logService?.Alarm("模块阶段测试失败", "ModuleTest", exception: error);
    }

    private void SetFeedback(string key)
    {
        _feedbackKey = key;
        _error = string.Empty;
        OnPropertyChanged(nameof(Feedback));
    }

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(SelectedState));
        OnPropertyChanged(nameof(ThreadStatus));
        (TestCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (StopCommand as RelayCommand)?.RaiseCanExecuteChanged();
        ExportLogCommand.RaiseCanExecuteChanged();
    }

    private void OnTick(object? sender, EventArgs args) => RefreshAccess();
    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        RefreshAccess();
        OnPropertyChanged(nameof(Feedback));
    }

    /// <summary>先阻止新测试并请求协作停止；实际模块线程由主窗口统一取消和回收。</summary>
    public void BeginShutdown()
    {
        _closing = true;
        _timer.Stop();
        _runningModule?.CancelPhaseTest();
        RefreshAccess();
    }

    public void Dispose()
    {
        BeginShutdown();
        _timer.Tick -= OnTick;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }
    #endregion
}
