using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Common.Mvvm;
using BasicConfig.Models;
using BasicConfig.Services;
using System.IO;
using Language.Services;
using Motion.Models;
using RunTimeData.Models;

namespace Pages.ViewModels;

public sealed class AxisControlViewModel : ObservableObject, IDisposable
{
    #region 属性
    private const string Permission = "AxisControl";
    private readonly AxisConfigService _configuration;
    private string _configurationMessage = string.Empty;
    public ObservableCollection<AxisConfiguration> AxisParameters { get; } = [];
    public string ConfigurationMessage { get => _configurationMessage; private set => SetProperty(ref _configurationMessage, value); }
    private AxisRuntimeState? _selectedAxis;
    private string _targetPosition = "0";
    private string _relativeDistance = "1";
    private string _velocity = "10";
    private readonly List<AsyncRelayCommand> _commands = [];
    public MotionControlSessionViewModel Session { get; }
    public ObservableCollection<AxisRuntimeState> Axes { get; } = [];
    public AxisRuntimeState? SelectedAxis
    {
        get => _selectedAxis;
        set { if (value is not null && !Axes.Contains(value)) return; if (SetProperty(ref _selectedAxis, value)) RefreshAccess(); }
    }
    public string TargetPosition { get => _targetPosition; set => SetProperty(ref _targetPosition, value); }
    public string RelativeDistance { get => _relativeDistance; set => SetProperty(ref _relativeDistance, value); }
    public string Velocity { get => _velocity; set => SetProperty(ref _velocity, value); }
    public bool HasAxes => Axes.Count > 0;
    private bool CanAxis => Session.IsConnected && Session.IsStateConfirmed && SelectedAxis is not null;
    private bool CanMove => CanAxis && SelectedAxis!.IsEnabled && !Session.Snapshot.EmergencyStopActive;
    #endregion

    #region 命令
    public AsyncRelayCommand ConnectCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand EnableCommand { get; }
    public AsyncRelayCommand DisableCommand { get; }
    public AsyncRelayCommand HomeCommand { get; }
    public AsyncRelayCommand MoveAbsoluteCommand { get; }
    public AsyncRelayCommand MoveRelativeCommand { get; }
    public AsyncRelayCommand StopCommand { get; }
    public AsyncRelayCommand EmergencyStopCommand { get; }
    #endregion

    #region 方法
    public AxisControlViewModel(MotionControlSessionViewModel session, AxisConfigService? configuration = null)
    {
        Session = session;
        _configuration = configuration ?? new AxisConfigService();
        ConnectCommand = Add(token => Session.Manager.ConnectAsync(token), () => !Session.IsConnected);
        DisconnectCommand = Add(token => Session.Manager.DisconnectAsync(token), () => Session.IsConnected);
        RefreshCommand = new AsyncRelayCommand(_ => { LoadConfiguration(); return Session.RefreshAsync(Permission); }, _ => Session.NormalAvailable(Permission), ex => Session.SetStatus("Motion_Failed"));
        _commands.Add(RefreshCommand);
        EnableCommand = Add(token => Session.Manager.EnableAxisAsync(SelectedAxis!.AxisId, true, token), () => CanAxis && !Session.Snapshot.EmergencyStopActive);
        DisableCommand = Add(token => Session.Manager.EnableAxisAsync(SelectedAxis!.AxisId, false, token), () => CanAxis);
        HomeCommand = Add(token => Session.Manager.HomeAsync(SelectedAxis!.AxisId, token), () => CanMove);
        MoveAbsoluteCommand = Add(token => MoveAsync(false, token), () => CanMove);
        MoveRelativeCommand = Add(token => MoveAsync(true, token), () => CanMove);
        StopCommand = Add(token => Session.Manager.StopAsync(SelectedAxis!.AxisId, token), () => Session.IsConnected && SelectedAxis is not null, true);
        EmergencyStopCommand = Add(token => Session.Manager.EmergencyStopAsync(token), () => Session.IsConnected, true);
        Session.PropertyChanged += OnSessionChanged;
        ReloadAxes();
        LoadConfiguration();
    }
    private void LoadConfiguration()
    {
        AxisParameters.Clear();
        try
        {
            // 参数只作展示，不按配置顺序推断控制卡地址，也不生成替代现场文件。
            if (!File.Exists(_configuration.ConfigPath)) throw new IOException($"轴配置文件不存在：{_configuration.ConfigPath}");
            var parameters = _configuration.Load();
            if (parameters.Any(axis => axis is null || axis.AxisNo < 0 || string.IsNullOrWhiteSpace(axis.AxisName) || string.IsNullOrWhiteSpace(axis.Type)) ||
                parameters.Select(axis => axis.AxisNo).Distinct().Count() != parameters.Count ||
                parameters.Select(axis => axis.AxisName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != parameters.Count)
                throw new IOException("轴配置包含无效字段、重复编号或重复名称。");
            foreach (var axis in parameters) AxisParameters.Add(axis);
            ConfigurationMessage = parameters.Count == 0 ? LanguageManager.GetString("Motion_AxisParametersEmpty") : string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            ConfigurationMessage = LanguageManager.GetString("Motion_AxisParametersFailed") + exception.Message;
        }
    }
    private AsyncRelayCommand Add(Func<CancellationToken, Task<MotionOperationResult>> execute, Func<bool> available, bool interrupt = false)
    {
        var command = Session.CreateCommand(Permission, execute, available, interrupt);
        _commands.Add(command);
        return command;
    }
    private Task<MotionOperationResult> MoveAsync(bool relative, CancellationToken token)
    {
        if (!decimal.TryParse(relative ? RelativeDistance : TargetPosition, NumberStyles.Number, CultureInfo.CurrentCulture, out var value)
            || !decimal.TryParse(Velocity, NumberStyles.Number, CultureInfo.CurrentCulture, out var velocity) || velocity <= 0)
        {
            Session.SetStatus("Motion_InvalidNumbers");
            return Task.FromResult(MotionOperationResult.Failed("Invalid numbers"));
        }
        var id = SelectedAxis!.AxisId;
        return relative ? Session.Manager.MoveRelativeAsync(id, value, velocity, token)
            : Session.Manager.MoveAbsoluteAsync(id, value, velocity, token);
    }
    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(Session.Snapshot)) ReloadAxes();
        RefreshAccess();
    }
    private void ReloadAxes()
    {
        var id = SelectedAxis?.AxisId;
        Axes.Clear();
        foreach (var axis in Session.Snapshot.Axes) Axes.Add(axis);
        SelectedAxis = Axes.FirstOrDefault(axis => axis.AxisId == id) ?? Axes.FirstOrDefault();
        OnPropertyChanged(nameof(HasAxes));
    }
    public void RefreshAccess() { foreach (var command in _commands) command.RaiseCanExecuteChanged(); }
    public void Dispose() => Session.PropertyChanged -= OnSessionChanged;
    #endregion
}
