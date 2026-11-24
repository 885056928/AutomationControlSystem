using System.ComponentModel;
using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Mvvm;
using Language.Services;
using Motion.Models;
using Motion.Services;

namespace Pages.ViewModels;

public sealed class SolenoidValveViewModel : ObservableObject, IDisposable
{
    public SolenoidValveViewModel(MotionControlSessionViewModel session, Func<bool> canOperateMachine,
        SolenoidValveConfigService? config = null, IoConfigService? io = null)
    {
        _session = session;
        _canOperateMachine = canOperateMachine;
        _config = config ?? new SolenoidValveConfigService();
        _io = io ?? new IoConfigService();
        ExtendCommand = new AsyncRelayCommand(ExtendAsync, CanActuate, _session.ReportError);
        RetractCommand = new AsyncRelayCommand(RetractAsync, CanActuate, _session.ReportError);
        DetectCommand = new AsyncRelayCommand(DetectAsync, CanDetect, _session.ReportError);
        _session.PropertyChanged += OnSessionChanged;
    }

    private const string Permission = "SolenoidValve";
    private readonly MotionControlSessionViewModel _session;
    private readonly Func<bool> _canOperateMachine;
    private readonly SolenoidValveConfigService _config;
    private readonly IoConfigService _io;
    private IReadOnlyList<ValveItem> _valves = [];
    private ValveItem? _selectedValve;
    private string _configurationMessage = string.Empty;
    private string _operationMessage = string.Empty;
    private bool _isActuating;
    private Task? _readback;

    public sealed record ValveItem(SolenoidValveConfiguration Configuration, SolenoidValveControl? Control, string ConfigurationError)
    {
        public string DisplayName => $"{Configuration.Id}  {Configuration.Name}";
    }

    #region 属性

    public IReadOnlyList<ValveItem> Valves
    {
        get => _valves;
        private set => SetProperty(ref _valves, value);
    }

    public ValveItem? SelectedValve
    {
        get => _selectedValve;
        set
        {
            if (SetProperty(ref _selectedValve, value))
            {
                OperationMessage = string.Empty;
                RefreshState();
            }
        }
    }

    public string ConfigPath => _config.ConfigPath;
    public bool HasValves => Valves.Count != 0;
    public bool CanSelectValve => !IsActuating;
    public bool IsActuating
    {
        get => _isActuating;
        private set
        {
            if (SetProperty(ref _isActuating, value))
            {
                OnPropertyChanged(nameof(CanSelectValve));
                RefreshAccess();
            }
        }
    }

    public string ConfigurationMessage
    {
        get => _configurationMessage;
        private set => SetProperty(ref _configurationMessage, value);
    }

    public string OperationMessage
    {
        get => _operationMessage;
        private set => SetProperty(ref _operationMessage, value);
    }

    private (bool? Extended, bool? Retracted, bool? Output) Feedback => _session.IsConnected && _session.IsStateConfirmed
        ? SelectedValve?.Control?.ReadState(_session.Snapshot) ?? (null, null, null)
        : (null, null, null);
    public bool? Extended => Feedback.Extended;
    public bool? Retracted => Feedback.Retracted;
    public string PositionText
    {
        get
        {
            var state = Feedback;
            return LanguageManager.GetString((state.Extended, state.Retracted) switch
            {
                (true, true) => "Valve_FeedbackConflict",
                (true, false) => "Valve_Extended",
                (false, true) => "Valve_Retracted",
                (false, false) => "Valve_NoPosition",
                _ => "Valve_Unknown"
            });
        }
    }

    #endregion

    #region 命令

    public AsyncRelayCommand ExtendCommand { get; }
    public AsyncRelayCommand RetractCommand { get; }
    public AsyncRelayCommand DetectCommand { get; }

    #endregion

    #region 方法

    /// <summary>进入页面时重读绑定。配置出错后清除旧绑定，避免继续按旧接线操作。</summary>
    public void ReloadConfiguration()
    {
        if (IsActuating || !_session.HasAccess(Permission)) return;
        var previousId = SelectedValve?.Configuration.Id;
        ConfigurationMessage = string.Empty;
        try
        {
            var configurations = _config.Load();
            if (configurations.Any(config => config is null)) throw new IOException($"电磁阀配置包含空项：{ConfigPath}");
            var enabled = configurations.Where(config => config.IsEnabled).ToArray();
            IReadOnlyList<IoPointConfiguration> inputs = enabled.Length == 0 ? [] : _io.LoadExistingInputs();
            IReadOnlyList<IoPointConfiguration> outputs = enabled.Length == 0 ? [] : _io.LoadExistingOutputs();
            Valves = configurations.Select(config => CreateItem(config, enabled, inputs, outputs)).ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Valves = [];
            ConfigurationMessage = error.Message;
            _session.ReportError(error);
        }

        SelectedValve = Valves.FirstOrDefault(item => SameId(item.Configuration.Id, previousId)) ?? Valves.FirstOrDefault();
        OnPropertyChanged(nameof(HasValves));
    }

    private static ValveItem CreateItem(SolenoidValveConfiguration config, IReadOnlyList<SolenoidValveConfiguration> enabled,
        IReadOnlyList<IoPointConfiguration> inputs, IReadOnlyList<IoPointConfiguration> outputs)
    {
        if (!config.IsEnabled) return new ValveItem(config, null, LanguageManager.GetString("Motion_IoDisabled"));
        if (string.IsNullOrWhiteSpace(config.Id) || string.IsNullOrWhiteSpace(config.Name) || !config.ExtendOn.HasValue || config.TimeoutMs <= 0)
            return new ValveItem(config, null, "请填写阀编号、名称、伸出逻辑输出值及有效的到位超时。");
        if (enabled.Count(item => SameId(item.Id, config.Id) || SameId(item.OutputId, config.OutputId)) > 1)
            return new ValveItem(config, null, "已启用的电磁阀编号或输出点位重复。");

        var output = ResolvePoint(outputs, config.OutputId);
        var extended = ResolvePoint(inputs, config.ExtendedInputId);
        var retracted = ResolvePoint(inputs, config.RetractedInputId);
        if (output is null || extended is null || retracted is null || SameId(extended.Id, retracted.Id))
            return new ValveItem(config, null, "请配置一个已启用的输出和两个不同且已启用的到位输入。");

        return new ValveItem(config, new SolenoidValveControl(output, extended, retracted, config.ExtendOn.Value,
            TimeSpan.FromMilliseconds(config.TimeoutMs)), string.Empty);
    }

    private static SolenoidValveControl.IoPoint? ResolvePoint(IReadOnlyList<IoPointConfiguration> points, string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var matches = points.Where(point => point is not null && SameId(point.Id, id)).Take(2).ToArray();
        if (matches.Length != 1 || !matches[0].IsEnabled || string.IsNullOrWhiteSpace(matches[0].ControllerId)) return null;
        var point = matches[0];
        return new SolenoidValveControl.IoPoint(point.Id.Trim(), point.ControllerId.Trim(), point.Reverse);
    }

    private static bool SameId(string? first, string? second) => string.Equals(first?.Trim(), second?.Trim(), StringComparison.OrdinalIgnoreCase);

    private bool CanDetect(object? parameter) => SelectedValve?.Control is not null && _session.IsConnected && _session.NormalAvailable(Permission);

    private bool CanActuate(object? parameter)
    {
        if (IsActuating || !CanDetect(parameter) || !_canOperateMachine() || _session.Snapshot.EmergencyStopActive) return false;
        var state = Feedback;
        return state.Output.HasValue && state.Extended.HasValue && state.Retracted.HasValue && !(state.Extended.Value && state.Retracted.Value);
    }

    private Task ExtendAsync(object? parameter) => ActuateAsync(extend: true);
    private Task RetractAsync(object? parameter) => ActuateAsync(extend: false);
    private Task DetectAsync(object? parameter) => _session.ExecuteAsync(Permission, DetectPositionAsync);

    private async Task<MotionOperationResult> DetectPositionAsync(CancellationToken token)
    {
        OperationMessage = string.Empty;
        try
        {
            if (_readback is { IsCompleted: false }) await _readback;
            await _session.Manager.RefreshRuntimeDataAsync(token);
            var state = Feedback;
            return state.Extended.HasValue && state.Retracted.HasValue && !(state.Extended.Value && state.Retracted.Value)
                ? MotionOperationResult.Ok(PositionText) : MotionOperationResult.Failed(PositionText);
        }
        catch (Exception error)
        {
            OperationMessage = error.Message;
            throw;
        }
    }

    private async Task ActuateAsync(bool extend)
    {
        if (!CanActuate(null) || SelectedValve?.Control is not { } control) return;

        IsActuating = true;
        OperationMessage = LanguageManager.GetString("Valve_Waiting");
        try
        {
            await _session.ExecuteAsync(Permission, ExecuteOperationAsync);
        }
        finally
        {
            IsActuating = false;
        }

        async Task<MotionOperationResult> ExecuteOperationAsync(CancellationToken token)
        {
            try
            {
                // 等已有后台回读结束，使用下发前的新快照重新确认位置和控制权限。
                if (_readback is { IsCompleted: false }) await _readback;
                await _session.Manager.RefreshRuntimeDataAsync(token);
                var result = _session.HasAccess(Permission) && _canOperateMachine()
                    ? await control.SetPositionAsync(_session.Manager, extend, token)
                    : MotionOperationResult.Failed(LanguageManager.GetString("Valve_ControlUnavailable"));
                OperationMessage = result.Message;
                return result;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                OperationMessage = LanguageManager.GetString("Motion_Cancelled");
                throw;
            }
            catch (Exception error)
            {
                OperationMessage = error.Message;
                throw;
            }
        }
    }

    /// <summary>由 Main 的页面时钟请求回读，合并重复请求并复用会话的资源释放规则。</summary>
    public Task RefreshReadbackAsync()
    {
        if (IsActuating || !CanDetect(null) || _readback is { IsCompleted: false }) return Task.CompletedTask;
        _readback = _session.RefreshReadbackAsync(Permission);
        return _readback;
    }

    public void RefreshAccess()
    {
        ExtendCommand.RaiseCanExecuteChanged();
        RetractCommand.RaiseCanExecuteChanged();
        DetectCommand.RaiseCanExecuteChanged();
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(_session.Snapshot) or nameof(_session.IsConnected) or nameof(_session.IsStateConfirmed)) RefreshState();
        if (args.PropertyName == nameof(_session.IsBusy)) RefreshAccess();
    }

    private void RefreshState()
    {
        OnPropertyChanged(nameof(Extended));
        OnPropertyChanged(nameof(Retracted));
        OnPropertyChanged(nameof(PositionText));
        RefreshAccess();
    }

    public void Dispose() => _session.PropertyChanged -= OnSessionChanged;

    #endregion
}
