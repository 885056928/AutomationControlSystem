using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Common.Mvvm;
using BasicConfig.Models;
using BasicConfig.Services;
using System.IO;
using System.Text;
using Language.Services;
using Motion.Models;
using RunTimeData.Models;
using Pages.Models;

namespace Pages.ViewModels;

public sealed partial class AxisControlViewModel : ObservableObject, IDisposable
{
    public AxisControlViewModel(MotionControlSessionViewModel session, AxisConfigService? configuration = null)
    {
        Session = session;
        OperationLogs = new(_operationLogs);
        ClearLogsCommand = new RelayCommand(
            ClearLogs,
            CanExecuteLogOperation);
        ExportLogsCommand = new AsyncRelayCommand(
            ExportLogsAsync,
            CanExecuteLogOperation,
            ReportExportLogsError);
        _configuration = configuration ?? new AxisConfigService();
        _speeds = new AxisSpeedConfigService(Path.GetDirectoryName(_configuration.ConfigPath));
        ClearSearchCommand = new RelayCommand(
            ClearSearch,
            CanExecuteClearSearch);
        RebuildSpeedGroups();
        ConnectCommand = new AsyncRelayCommand(
            ExecuteConnectAsync,
            CanExecuteConnect,
            Session.ReportError);
        DisconnectCommand = new AsyncRelayCommand(
            ExecuteDisconnectAsync,
            CanExecuteDisconnect,
            Session.ReportError);
        RefreshCommand = new AsyncRelayCommand(
            ExecuteRefreshAsync,
            CanExecuteNormalOperation,
            Session.ReportError);
        EnableCommand = new AsyncRelayCommand(
            ExecuteEnableAsync,
            CanExecuteEnable,
            Session.ReportError);
        DisableCommand = new AsyncRelayCommand(
            ExecuteDisableAsync,
            CanExecuteDisable,
            Session.ReportError);
        HomeCommand = new AsyncRelayCommand(
            ExecuteHomeAsync,
            CanHomeWithParameters,
            Session.ReportError);
        MoveAbsoluteCommand = new AsyncRelayCommand(
            ExecuteMoveAbsoluteAsync,
            CanAbsoluteWithParameters,
            Session.ReportError);
        MoveRelativeCommand = new AsyncRelayCommand(
            ExecuteMoveRelativeAsync,
            CanRelativeWithParameters,
            Session.ReportError);
        MoveVelocityPositiveCommand = new AsyncRelayCommand(
            ExecuteMoveVelocityPositiveAsync,
            CanExecuteMove,
            Session.ReportError);
        MoveVelocityNegativeCommand = new AsyncRelayCommand(
            ExecuteMoveVelocityNegativeAsync,
            CanExecuteMove,
            Session.ReportError);
        StopCommand = new AsyncRelayCommand(
            ExecuteStopAsync,
            CanExecuteStop,
            Session.ReportError);
        EmergencyStopCommand = new AsyncRelayCommand(
            ExecuteEmergencyStopAsync,
            CanExecuteEmergencyStop,
            Session.ReportError);
        ClearAlarmCommand = new AsyncRelayCommand(
            ExecuteClearAlarmAsync,
            CanClearAlarm,
            Session.ReportError);
        StartJogCommand = new RelayCommand(
            ExecuteStartJog,
            CanStartJog);
        StopJogCommand = new RelayCommand(ExecuteStopJog);
        ReciprocateCommand = new AsyncRelayCommand(
            ExecuteReciprocateAsync,
            CanReciprocate,
            Session.ReportError);
        SaveSpeedParametersCommand = new RelayCommand(
            ExecuteSaveSpeedParameters,
            CanSaveSpeedParameters);
        _commands.AddRange([
            ConnectCommand, DisconnectCommand, RefreshCommand, EnableCommand, DisableCommand, HomeCommand,
            MoveAbsoluteCommand, MoveRelativeCommand, MoveVelocityPositiveCommand, MoveVelocityNegativeCommand,
            StopCommand, EmergencyStopCommand]);
        Session.PropertyChanged += OnSessionChanged;
        LanguageManager.LanguageChanged += OnLanguageChanged;
        InitializeManualReadback();
        LoadConfiguration();
        ReloadAxes();
    }

    #region 属性
    private readonly ObservableCollection<string> _operationLogs = [];
    private long _operationSequence;
    private string _logFeedback = string.Empty;
    public ReadOnlyObservableCollection<string> OperationLogs { get; }
    public string LogText => string.Join(Environment.NewLine, _operationLogs);
    public string LogFeedback { get => _logFeedback; private set => SetProperty(ref _logFeedback, value); }
    private const string Permission = "AxisControl";
    private readonly AxisConfigService _configuration;
    private readonly AxisSpeedConfigService _speeds;
    private readonly List<ConfiguredAxis> _allConfiguredAxes = [];
    private ConfiguredAxis? _selectedConfiguredAxis;
    private bool _updatingRows;
    private string _searchText = string.Empty;
    private MotionGroupOption _selectedGroup = new(null, string.Empty);
    private MotionGroupOption _selectedSpeedGroup = new("Home", string.Empty);
    private string _speedConfigurationMessage = string.Empty;
    private string _speedConfigPath = string.Empty;
    public ObservableCollection<ConfiguredAxis> ConfiguredAxes { get; } = [];
    public ObservableCollection<MotionGroupOption> Groups { get; } = [];
    public ObservableCollection<MotionGroupOption> SpeedGroups { get; } = [];
    public ObservableCollection<AxisSpeedParameter> SpeedParameters { get; } = [];
    public IEnumerable<AxisSpeedParameter> VisibleSpeedParameters => SpeedParameters.Where(parameter => parameter.GroupKey == SelectedSpeedGroup.Value);
    public string SpeedConfigurationMessage { get => _speedConfigurationMessage; private set => SetProperty(ref _speedConfigurationMessage, value); }
    public string SpeedConfigPath { get => _speedConfigPath; private set => SetProperty(ref _speedConfigPath, value); }
    public MotionGroupOption SelectedGroup
    {
        get => _selectedGroup;
        set { if (!IsManualRunActive && value is not null && Groups.Contains(value) && SetProperty(ref _selectedGroup, value)) ApplyFilters(); }
    }
    public MotionGroupOption SelectedSpeedGroup
    {
        get => _selectedSpeedGroup;
        set { if (value is not null && SpeedGroups.Contains(value) && SetProperty(ref _selectedSpeedGroup, value)) OnPropertyChanged(nameof(VisibleSpeedParameters)); }
    }
    public string SearchText
    {
        get => _searchText;
        set { if (!IsManualRunActive && SetProperty(ref _searchText, value)) { ApplyFilters(); ClearSearchCommand.RaiseCanExecuteChanged(); } }
    }
    public ConfiguredAxis? SelectedConfiguredAxis
    {
        get => _selectedConfiguredAxis;
        set
        {
            if (_updatingRows || (value is not null && !ConfiguredAxes.Contains(value))) return;
            // 持续运动时禁止换目标，但允许当前轴随回读替换为新的状态行。
            if (IsManualRunActive && value?.AxisName != _selectedConfiguredAxis?.AxisName) return;
            var previous = _selectedConfiguredAxis?.AxisName;
            // 快照重建会产生值相等的新行；选择器必须持有当前集合中的实例，才能持续显示选中边框。
            if (ReferenceEquals(_selectedConfiguredAxis, value)) return;
            _selectedConfiguredAxis = value;
            OnPropertyChanged(nameof(SelectedConfiguredAxis));
            SetProperty(ref _selectedAxis, value?.Runtime, nameof(SelectedAxis));
            if (previous != value?.AxisName)
            {
                ClearManualDrafts();
                LoadSpeedParameters();
            }
            OnPropertyChanged(nameof(HasSelectedAxis)); RefreshAccess();
        }
    }
    public bool HasSelectedAxis => SelectedConfiguredAxis is not null;
    public string FilterSummary => string.Format(LanguageManager.GetString("Motion_AxisFilterSummary"), ConfiguredAxes.Count, AxisParameters.Count);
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
        set
        {
            if (value is null) { SelectedConfiguredAxis = null; return; }
            var row = ConfiguredAxes.FirstOrDefault(axis => axis.Runtime?.AxisId == value.AxisId);
            if (row is not null) SelectedConfiguredAxis = row;
        }
    }
    public string TargetPosition { get => _targetPosition; set => SetProperty(ref _targetPosition, value); }
    public string RelativeDistance { get => _relativeDistance; set => SetProperty(ref _relativeDistance, value); }
    public string Velocity
    {
        get => _velocity;
        set
        {
            if (!SetProperty(ref _velocity, value)) return;
            // 保留旧调用方的统一速度入口；新界面直接编辑各选项卡独立草稿。
            foreach (var tab in new[] { RelativeMotion, AbsoluteMotion })
                if (tab.Parameters.FirstOrDefault(item => item.Key == "Velocity") is { } velocityParameter) velocityParameter.Value = value;
        }
    }
    public bool HasAxes => ConfiguredAxes.Count > 0;
    private bool CanAxis => Session.IsConnected && Session.IsStateConfirmed && SelectedConfiguredAxis is { IsMapped: true } && SelectedAxis is not null;
    private bool CanMove => CanAxis && SelectedAxis!.IsEnabled && !SelectedConfiguredAxis!.HasAlarm && !SelectedAxis.IsMoving && !Session.Snapshot.EmergencyStopActive;
    #endregion

    #region 命令
    public RelayCommand ClearSearchCommand { get; }
    public AsyncRelayCommand ConnectCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand EnableCommand { get; }
    public AsyncRelayCommand DisableCommand { get; }
    public AsyncRelayCommand HomeCommand { get; }
    public AsyncRelayCommand MoveAbsoluteCommand { get; }
    public AsyncRelayCommand MoveRelativeCommand { get; }
    public AsyncRelayCommand MoveVelocityPositiveCommand { get; }
    public AsyncRelayCommand MoveVelocityNegativeCommand { get; }
    public RelayCommand ClearLogsCommand { get; }
    public AsyncRelayCommand ExportLogsCommand { get; }
    public AsyncRelayCommand StopCommand { get; }
    public AsyncRelayCommand EmergencyStopCommand { get; }
    #endregion

    #region 方法
    /// <summary>读取并校验现场轴配置，更新分组与运行状态映射；加载失败时显示具体原因。</summary>
    private void LoadConfiguration()
    {
        AxisParameters.Clear();
        try
        {
            // 仅按明确的逻辑轴标识关联运行状态，不按配置顺序推断地址，也不生成替代现场文件。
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
        RebuildGroups(); RebuildConfiguredAxes();
    }
    /// <summary>清空当前窗口的轴操作记录和导出反馈，并更新日志命令状态。</summary>
    private void ClearLogs(object? parameter)
    {
        _operationLogs.Clear();
        LogFeedback = string.Empty;
        NotifyLogsChanged();
    }

    /// <summary>仅在具备轴控制权限且当前窗口存在记录时允许清空或导出日志。</summary>
    private bool CanExecuteLogOperation(object? parameter) => Session.HasAccess(Permission) && _operationLogs.Count > 0;

    /// <summary>将日志导出的异常原因显示在当前窗口的反馈区域。</summary>
    private void ReportExportLogsError(Exception error) =>
        LogFeedback = LanguageManager.GetString("Motion_LogExportFailed") + error.Message;

    /// <summary>清空轴搜索条件，并由属性更新触发列表筛选。</summary>
    private void ClearSearch(object? parameter) => SearchText = string.Empty;

    /// <summary>搜索条件非空时才允许清空搜索。</summary>
    private bool CanExecuteClearSearch(object? parameter) => !string.IsNullOrEmpty(SearchText);

    /// <summary>具备轴控制权限且会话空闲时才允许普通操作。</summary>
    private bool CanExecuteNormalOperation(object? parameter) => Session.HasAccess(Permission) && !Session.IsBusy && Session.NormalAvailable(Permission);

    /// <summary>具备权限、会话空闲且尚未连接时才允许发起连接。</summary>
    private bool CanExecuteConnect(object? parameter) => Session.NormalAvailable(Permission) && !Session.IsConnected;

    /// <summary>具备权限、会话空闲且已经连接时才允许断开连接。</summary>
    private bool CanExecuteDisconnect(object? parameter) => Session.NormalAvailable(Permission) && Session.IsConnected;

    /// <summary>会话空闲、所选轴映射与状态有效且未急停时才允许使能。</summary>
    private bool CanExecuteEnable(object? parameter) => Session.NormalAvailable(Permission) && CanAxis && !Session.Snapshot.EmergencyStopActive;

    /// <summary>会话空闲且所选轴映射与状态有效时允许撤销使能。</summary>
    private bool CanExecuteDisable(object? parameter) => Session.NormalAvailable(Permission) && CanAxis;

    /// <summary>会话空闲且所选轴已使能、状态有效并未急停时才允许运动。</summary>
    private bool CanExecuteMove(object? parameter) => Session.NormalAvailable(Permission) && CanMove;

    /// <summary>具备权限且已连接并选中映射轴时允许停止，不受普通操作忙碌状态限制。</summary>
    private bool CanExecuteStop(object? parameter) => Session.HasAccess(Permission) && Session.IsConnected &&
        SelectedConfiguredAxis is { IsMapped: true } && SelectedAxis is not null;

    /// <summary>具备轴控制权限且已连接时允许急停，不受普通操作忙碌状态限制。</summary>
    private bool CanExecuteEmergencyStop(object? parameter) => Session.HasAccess(Permission) && Session.IsConnected;

    /// <summary>通过会话执行控制器连接，并记录不关联单轴的连接日志。</summary>
    private Task ExecuteConnectAsync(object? parameter) =>
        ExecuteOperationAsync("Motion_Connect", Session.Manager.ConnectAsync, axisOperation: false);

    /// <summary>通过会话断开控制器连接，并记录不关联单轴的断开日志。</summary>
    private Task ExecuteDisconnectAsync(object? parameter) =>
        ExecuteOperationAsync("Motion_Disconnect", Session.Manager.DisconnectAsync, axisOperation: false);

    /// <summary>通过会话重新读取轴配置和运行状态，并记录刷新结果。</summary>
    private Task ExecuteRefreshAsync(object? parameter) =>
        ExecuteOperationAsync("Motion_Refresh", RefreshRuntimeDataAsync, axisOperation: false);

    /// <summary>通过会话执行所选轴使能并记录请求与结果。</summary>
    private Task ExecuteEnableAsync(object? parameter) => ExecuteOperationAsync("Motion_Enable", EnableAxisAsync);

    /// <summary>通过会话撤销所选轴使能并记录请求与结果。</summary>
    private Task ExecuteDisableAsync(object? parameter) => ExecuteOperationAsync("Motion_Disable", DisableAxisAsync);

    /// <summary>通过会话执行所选轴回零并记录请求与结果。</summary>
    private Task ExecuteHomeAsync(object? parameter) => ExecuteProfileMotionAsync(AxisManualMotionMode.Home, HomeMotion, "Motion_Home");

    /// <summary>通过会话执行绝对定位，并在请求日志中记录目标位置和速度。</summary>
    private Task ExecuteMoveAbsoluteAsync(object? parameter) =>
        ExecuteProfileMotionAsync(AxisManualMotionMode.Absolute, AbsoluteMotion, "Motion_Absolute", TargetPosition);

    /// <summary>通过会话执行相对定位，并在请求日志中记录移动距离和速度。</summary>
    private Task ExecuteMoveRelativeAsync(object? parameter) =>
        ExecuteProfileMotionAsync(AxisManualMotionMode.Relative, RelativeMotion, "Motion_Relative", RelativeDistance);

    /// <summary>通过会话执行正向连续运动，并记录输入速度和操作结果。</summary>
    private Task ExecuteMoveVelocityPositiveAsync(object? parameter) =>
        ExecuteOperationAsync("Motion_VelocityPositive", MoveVelocityPositiveAsync, GetVelocityInput);

    /// <summary>通过会话执行反向连续运动，并记录输入速度和操作结果。</summary>
    private Task ExecuteMoveVelocityNegativeAsync(object? parameter) =>
        ExecuteOperationAsync("Motion_VelocityNegative", MoveVelocityNegativeAsync, GetVelocityInput);

    /// <summary>以中断操作方式停止所选轴，允许在普通操作忙碌时下发并记录结果。</summary>
    private Task ExecuteStopAsync(object? parameter)
    {
        if (IsManualRunActive)
        {
            CancelManualMotion();
            return ManualMotionTask;
        }
        return ExecuteOperationAsync("Motion_Stop", StopAxisAsync, interrupt: true);
    }

    /// <summary>以中断操作方式执行全局急停，并记录不关联单轴的急停结果。</summary>
    private Task ExecuteEmergencyStopAsync(object? parameter) =>
        ExecuteOperationAsync("Motion_Emergency", Session.Manager.EmergencyStopAsync, interrupt: true, axisOperation: false);

    /// <summary>将轴操作及日志回调交由会话统一鉴权、跟踪任务并管理忙碌状态。</summary>
    private Task ExecuteOperationAsync(string operationKey, Func<CancellationToken, Task<MotionOperationResult>> execute,
        Func<string>? inputs = null, bool interrupt = false, bool axisOperation = true)
    {
        // 命令仍通过会话统一鉴权、记录忙碌状态并回收任务；日志回调保留本次操作的参数。
        return Session.ExecuteAsync(Permission, RecordCurrentOperationAsync, interrupt);

        // 沿用本次命令的操作和参数回调，记录会话实际执行的请求及结果。
        Task<MotionOperationResult> RecordCurrentOperationAsync(CancellationToken token) =>
            RecordOperationAsync(operationKey, execute, inputs, axisOperation, token);
    }

    /// <summary>先重载轴及速度配置，再等待管理器回读运行状态。</summary>
    private async Task<MotionOperationResult> RefreshRuntimeDataAsync(CancellationToken token)
    {
        LoadConfiguration();
        LoadSpeedParameters();
        await Session.Manager.RefreshRuntimeDataAsync(token);
        return MotionOperationResult.Ok("Refreshed");
    }

    /// <summary>向管理器下发所选轴的使能请求，并传递会话取消标记。</summary>
    private Task<MotionOperationResult> EnableAxisAsync(CancellationToken token) =>
        Session.Manager.EnableAxisAsync(SelectedAxis!.AxisId, true, token);

    /// <summary>向管理器下发所选轴的撤销使能请求，并传递会话取消标记。</summary>
    private Task<MotionOperationResult> DisableAxisAsync(CancellationToken token) =>
        Session.Manager.EnableAxisAsync(SelectedAxis!.AxisId, false, token);

    /// <summary>向管理器下发所选轴的停止请求。</summary>
    private Task<MotionOperationResult> StopAxisAsync(CancellationToken token) => Session.Manager.StopAsync(SelectedAxis!.AxisId, token);

    /// <summary>按当前输入速度执行所选轴的正向连续运动。</summary>
    private Task<MotionOperationResult> MoveVelocityPositiveAsync(CancellationToken token) => MoveVelocityAsync(false, token);

    /// <summary>按当前输入速度执行所选轴的反向连续运动。</summary>
    private Task<MotionOperationResult> MoveVelocityNegativeAsync(CancellationToken token) => MoveVelocityAsync(true, token);

    /// <summary>读取连续运动的当前速度输入，供请求日志记录。</summary>
    private string GetVelocityInput() => Velocity;

    /// <summary>为请求分配序号并固定日志所属轴，记录成功、拒绝、取消或异常后返回结果或继续抛出异常。</summary>
    private async Task<MotionOperationResult> RecordOperationAsync(string key, Func<CancellationToken, Task<MotionOperationResult>> execute,
        Func<string>? inputs, bool axisOperation, CancellationToken token, string? fixedAxis = null)
    {
        // 保存请求时的轴与编号，切换选择或停止指令插入后，返回日志仍归属原操作。
        var number = ++_operationSequence;
        var axis = fixedAxis ?? (axisOperation ? SelectedAxis!.AxisId : "-");
        var operation = LanguageManager.GetString(key);
        AppendLog(number, axis, operation, "Motion_LogRequest", inputs?.Invoke() ?? string.Empty);
        try
        {
            var result = await execute(token);
            AppendLog(number, axis, operation, result.Success ? "Motion_LogSuccess" : "Motion_LogRejected", result.Message);
            return result;
        }
        catch (OperationCanceledException)
        {
            AppendLog(number, axis, operation, "Motion_LogCancelled", LanguageManager.GetString("Motion_Cancelled"));
            throw;
        }
        catch (Exception error)
        {
            // 当前窗口保留原始失败原因，再交回会话统一处理状态失效与系统日志。
            AppendLog(number, axis, operation, "Motion_LogException", error.Message);
            throw;
        }
    }
    /// <summary>追加带时间、序号、轴标识和操作阶段的窗口日志，并通知界面更新。</summary>
    private void AppendLog(long number, string axis, string operation, string stage, string message)
    {
        _operationLogs.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [#{number}] [{axis}] {operation} · {LanguageManager.GetString(stage)} {message}");
        NotifyLogsChanged();
    }
    /// <summary>更新日志文本绑定及清空、导出命令的可用状态。</summary>
    private void NotifyLogsChanged()
    {
        OnPropertyChanged(nameof(LogText));
        ClearLogsCommand.RaiseCanExecuteChanged(); ExportLogsCommand.RaiseCanExecuteChanged();
    }
    /// <summary>将选定路径时的窗口日志快照导出为带 BOM 的 UTF-8 文本；未传路径时先选择文件。</summary>
    private async Task ExportLogsAsync(object? parameter)
    {
        var path = parameter as string;
        if (path is null)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = LanguageManager.GetString("Motion_LogExport"), Filter = "Text (*.txt)|*.txt",
                FileName = $"AxisLog_{DateTime.Now:yyyyMMdd_HHmmss}.txt", DefaultExt = ".txt", AddExtension = true
            };
            if (dialog.ShowDialog() != true) return;
            path = dialog.FileName;
        }
        // 仅导出选择路径后此刻窗口中的快照；不读取系统历史日志，也不混入随后返回的记录。
        var visible = _operationLogs.ToArray();
        await File.WriteAllLinesAsync(path, visible, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        LogFeedback = LanguageManager.GetString("Motion_LogExported") + path;
    }
    /// <summary>按当前区域格式校验正速度输入，再按指定方向下发连续运动；无效输入仅反馈失败。</summary>
    private Task<MotionOperationResult> MoveVelocityAsync(bool negative, CancellationToken token)
    {
        if (!decimal.TryParse(Velocity, NumberStyles.Number, CultureInfo.CurrentCulture, out var velocity) || velocity <= 0)
        {
            Session.SetStatus("Motion_InvalidNumbers");
            return Task.FromResult(MotionOperationResult.Failed("Invalid numbers"));
        }
        return Session.Manager.MoveVelocityAsync(SelectedAxis!.AxisId, negative ? -velocity : velocity, token);
    }
    /// <summary>快照或状态确认标记变化时重建轴列表，并在会话变化后刷新命令状态。</summary>
    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(Session.Snapshot) or nameof(Session.IsStateConfirmed)) ReloadAxes();
        if (IsManualRunActive && (!Session.HasAccess(Permission) || !Session.IsConnected)) CancelManualMotion();
        RefreshAccess();
    }
    /// <summary>读取当前快照中的轴状态，再重建现场配置与运行轴的对应关系。</summary>
    private void ReloadAxes()
    {
        Axes.Clear();
        foreach (var axis in Session.Snapshot.Axes) Axes.Add(axis);
        RebuildConfiguredAxes();
    }
    /// <summary>按逻辑名称、轴号和控制器唯一匹配运行轴，并重新应用页面筛选。</summary>
    private void RebuildConfiguredAxes()
    {
        _allConfiguredAxes.Clear();
        foreach (var configuration in AxisParameters)
        {
            // 逻辑名称、连接时轴号与控制器必须一致；配置换卡/换轴后需重新登录建立连接，禁止误用旧目标。
            var matches = Session.Snapshot.Axes.Where(axis => string.Equals(axis.AxisId, configuration.AxisName, StringComparison.OrdinalIgnoreCase)
                && (!axis.AxisNo.HasValue || axis.AxisNo == configuration.AxisNo)
                && (string.IsNullOrEmpty(axis.ControllerId) || string.Equals(axis.ControllerId, configuration.ControllerId?.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
            _allConfiguredAxes.Add(new ConfiguredAxis { Configuration = configuration, Runtime = matches.Length == 1 ? matches[0] : null,
                IsStateConfirmed = Session.IsConnected && Session.IsStateConfirmed });
        }
        ApplyFilters();
    }
    /// <summary>从轴配置重建本地化分组，并尽量保留原选中分组。</summary>
    private void RebuildGroups()
    {
        var selected = SelectedGroup.Value;
        Groups.Clear(); Groups.Add(new(null, LanguageManager.GetString("Motion_IoAllGroups")));
        foreach (var group in AxisParameters.Select(axis => string.IsNullOrWhiteSpace(axis.Group) ? string.Empty : axis.Group)
                     .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            Groups.Add(new(group, group.Length == 0 ? LanguageManager.GetString("Motion_IoUngrouped") : group));
        _selectedGroup = Groups.FirstOrDefault(group => string.Equals(group.Value, selected, StringComparison.OrdinalIgnoreCase)) ?? Groups[0];
        OnPropertyChanged(nameof(SelectedGroup));
    }
    /// <summary>优先按搜索词跨分组匹配轴信息；搜索为空时再按所选分组筛选。</summary>
    private bool MatchesFilter(ConfiguredAxis axis)
    {
        var query = SearchText.Trim();
        if (query.Length > 0)
            return new[] { axis.AxisName, axis.Description, axis.Group, axis.Type, axis.AxisNo.ToString(CultureInfo.InvariantCulture) }
                .Any(value => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);
        return SelectedGroup.Value is null || string.Equals(string.IsNullOrWhiteSpace(axis.Group) ? string.Empty : axis.Group, SelectedGroup.Value, StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>重建可见轴列表并保留仍可见的原轴，原轴被隐藏时清空操作目标。</summary>
    private void ApplyFilters()
    {
        var name = SelectedConfiguredAxis?.AxisName;
        _updatingRows = true;
        try
        {
            ConfiguredAxes.Clear();
            foreach (var axis in _allConfiguredAxes.Where(MatchesFilter)) ConfiguredAxes.Add(axis);
        }
        finally
        {
            _updatingRows = false;
        }
        // 筛选隐藏当前轴后清空选择，不能自动把现有位置输入指向另一根轴。
        SelectedConfiguredAxis = ConfiguredAxes.FirstOrDefault(axis => axis.AxisName == name);
        OnPropertyChanged(nameof(SelectedConfiguredAxis));
        OnPropertyChanged(nameof(HasAxes)); OnPropertyChanged(nameof(FilterSummary)); RefreshAccess();
    }
    /// <summary>重建各运动类型的本地化速度分组，并保留有效的原选择。</summary>
    private void RebuildSpeedGroups()
    {
        var selected = SelectedSpeedGroup.Value;
        SpeedGroups.Clear();
        foreach (var key in new[] { "Home", "Relative", "Absolute", "Velocity", "Jog" })
            SpeedGroups.Add(new(key, LanguageManager.GetString("Motion_SpeedGroup_" + key)));
        _selectedSpeedGroup = SpeedGroups.FirstOrDefault(group => group.Value == selected) ?? SpeedGroups[0];
        OnPropertyChanged(nameof(SelectedSpeedGroup)); OnPropertyChanged(nameof(VisibleSpeedParameters));
    }
    /// <summary>以只读方式加载所选轴的速度参数，并显示配置缺失、旧版配置或读取失败的提示。</summary>
    private void LoadSpeedParameters()
    {
        SpeedParameters.Clear(); SpeedConfigurationMessage = string.Empty; SpeedConfigPath = string.Empty;
        OnPropertyChanged(nameof(VisibleSpeedParameters));
        if (SelectedConfiguredAxis is null)
        {
            SpeedConfigurationMessage = LanguageManager.GetString("Motion_SelectAxisParameters");
            return;
        }
        try
        {
            var axis = SelectedConfiguredAxis.Configuration;
            SpeedConfigPath = _speeds.GetConfigPath(axis.AxisName);
            var exists = File.Exists(SpeedConfigPath);
            var speed = ReadManualSpeedConfiguration(axis);
            SynchronizeManualDrafts(speed);
            AddSpeed("Home", "Home.Mode", "Motion_HomeMode", speed.Home.Mode);
            AddSpeed("Home", "Home.SearchVelocity", "Motion_HomeSearchVelocity", speed.Home.SearchVelocity);
            AddSpeed("Home", "Home.CrawlVelocity", "Motion_HomeCrawlVelocity", speed.Home.CrawlVelocity);
            AddSpeed("Home", "Home.Acceleration", "Motion_SpeedAcceleration", speed.Home.Acceleration);
            AddSpeed("Home", "Home.Jerk", "Motion_HomeJerk", speed.Home.Jerk);
            AddSpeed("Home", "Home.Offset", "Motion_HomeOffset", speed.Home.Offset);
            AddSpeed("Home", "Home.ClearPositionAfterHome", "Motion_HomeClearPosition", speed.Home.ClearPositionAfterHome);
            AddMotionSpeed("Relative", speed.Relative);
            AddMotionSpeed("Absolute", speed.Absolute);
            AddMotionSpeed("Velocity", speed.Velocity);
            AddSpeed("Jog", "JogVelocity", "Motion_SpeedJog", speed.JogVelocity);
            if (!exists)
            {
                var legacy = Path.Combine(_speeds.DirectoryPath, "Axis" + axis.AxisNo.ToString(CultureInfo.InvariantCulture) + "Speed.json");
                SpeedConfigurationMessage = LanguageManager.GetString(File.Exists(legacy) ? "Motion_SpeedLegacyReadOnly" : "Motion_SpeedMissingReadOnly");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            SpeedParameters.Clear();
            ClearManualDrafts();
            SpeedConfigurationMessage = LanguageManager.GetString("Motion_SpeedLoadFailed") + error.Message;
        }
        OnPropertyChanged(nameof(VisibleSpeedParameters));
    }
    /// <summary>将一组运动配置中的速度、加减速及加加速度参数加入展示列表。</summary>
    private void AddMotionSpeed(string group, AxisMotionConfiguration speed)
    {
        AddSpeed(group, group + ".Velocity", "Motion_SpeedRun", speed.Velocity);
        AddSpeed(group, group + ".StartVelocity", "Motion_SpeedStart", speed.StartVelocity);
        AddSpeed(group, group + ".StopVelocity", "Motion_SpeedStop", speed.StopVelocity);
        AddSpeed(group, group + ".Acceleration", "Motion_SpeedAcceleration", speed.Acceleration);
        AddSpeed(group, group + ".Deceleration", "Motion_SpeedDeceleration", speed.Deceleration);
        AddSpeed(group, group + ".AccelerationJerk", "Motion_SpeedAccelerationJerk", speed.AccelerationJerk);
        AddSpeed(group, group + ".DecelerationJerk", "Motion_SpeedDecelerationJerk", speed.DecelerationJerk);
    }
    /// <summary>将速度参数转换为当前语言和区域格式的展示项。</summary>
    private void AddSpeed(string group, string key, string title, object? value)
    {
        var text = value switch
        {
            null => LanguageManager.GetString("Motion_SpeedNotConfigured"),
            bool flag => LanguageManager.GetString(flag ? "Motion_ValueYes" : "Motion_ValueNo"),
            IFormattable number => number.ToString(null, CultureInfo.CurrentCulture),
            _ => value.ToString()!
        };
        SpeedParameters.Add(new(group, key, LanguageManager.GetString(title), text));
    }
    /// <summary>语言切换后重建分组、轴行及速度参数中的本地化内容。</summary>
    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        RebuildGroups(); RebuildSpeedGroups(); RebuildConfiguredAxes(); LoadSpeedParameters();
    }
    /// <summary>根据最新会话权限和轴状态重新评估运动及日志命令的可用性。</summary>
    public void RefreshAccess()
    {
        foreach (var command in _commands) command.RaiseCanExecuteChanged();
        ClearLogsCommand.RaiseCanExecuteChanged(); ExportLogsCommand.RaiseCanExecuteChanged();
        RefreshManualAccess();
    }
    /// <summary>解除会话与语言事件订阅，避免已退出页面继续响应更新。</summary>
    public void Dispose()
    {
        DisposeManualControls();
        Session.PropertyChanged -= OnSessionChanged;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }
    #endregion
}
