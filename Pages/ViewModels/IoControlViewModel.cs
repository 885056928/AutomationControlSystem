using System.Collections.ObjectModel;
using System.ComponentModel;
using Common.Mvvm;
using BasicConfig.Models;
using BasicConfig.Services;
using Pages.Models;
using Pages.Services;
using System.IO;
using Motion.Models;
using RunTimeData.Models;
using Language.Services;

namespace Pages.ViewModels;

public sealed class IoControlViewModel : ObservableObject, IDisposable
{
    public IoControlViewModel(MotionControlSessionViewModel session, IoConfigService? configuration = null)
    {
        Session = session;
        _configuration = configuration ?? new IoConfigService();
        ClearSearchCommand = new RelayCommand(
            ClearSearch,
            CanExecuteClearSearch);
        ClearLogsCommand = new RelayCommand(
            ClearLogs,
            CanExecuteLogOperation);
        ExportLogsCommand = new AsyncRelayCommand(
            ExportLogsAsync,
            CanExecuteLogOperation,
            ReportExportLogsError);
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
        SetOutputOnCommand = new AsyncRelayCommand(
            ExecuteSetOutputOnAsync,
            CanExecuteWriteOutput,
            Session.ReportError);
        SetOutputOffCommand = new AsyncRelayCommand(
            ExecuteSetOutputOffAsync,
            CanExecuteWriteOutput,
            Session.ReportError);
        ToggleOutputCommand = new AsyncRelayCommand(
            ToggleOutputAsync,
            CanExecuteToggleOutput,
            ReportToggleOutputError);
        EmergencyStopCommand = new AsyncRelayCommand(
            ExecuteEmergencyStopAsync,
            CanExecuteEmergencyStop,
            Session.ReportError);
        Session.PropertyChanged += OnSessionChanged;
        LanguageManager.LanguageChanged += OnLanguageChanged;
        LoadConfiguration();
    }

    #region 属性
    private const string Permission = "IOControl";
    private readonly IoConfigService _configuration;
    private readonly List<string> _operationLogs = [];
    private long _operationSequence;
    private string _logFeedback = string.Empty;
    private List<IoPointConfiguration> _inputConfiguration = [];
    private List<IoPointConfiguration> _outputConfiguration = [];
    private string _configurationMessage = string.Empty;
    private ConfiguredIoPoint? _selectedOutput;
    private readonly List<ConfiguredIoPoint> _allInputs = [], _allOutputs = [];
    private string _searchText = string.Empty;
    private MotionGroupOption _selectedGroup = new(null, string.Empty);
    public ObservableCollection<MotionGroupOption> Groups { get; } = [];
    public MotionGroupOption SelectedGroup
    {
        get => _selectedGroup;
        set { if (value is not null && Groups.Contains(value) && SetProperty(ref _selectedGroup, value)) ApplyFilters(); }
    }
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilters(); ClearSearchCommand.RaiseCanExecuteChanged();
            }
        }
    }
    public string FilterSummary => string.Format(LanguageManager.GetString("Motion_IoFilterSummary"), Inputs.Count, _allInputs.Count, Outputs.Count, _allOutputs.Count);
    public string InputEmptyMessage => LanguageManager.GetString(_allInputs.Count == 0 ? "Motion_NoInputs" : "Motion_IoNoMatches");
    public string OutputEmptyMessage => LanguageManager.GetString(_allOutputs.Count == 0 ? "Motion_NoOutputs" : "Motion_IoNoMatches");
    public string ConfigurationMessage { get => _configurationMessage; private set => SetProperty(ref _configurationMessage, value); }
    public string LogText => string.Join(Environment.NewLine, _operationLogs);
    public string LogFeedback { get => _logFeedback; private set => SetProperty(ref _logFeedback, value); }
    public MotionControlSessionViewModel Session { get; }
    public ObservableCollection<ConfiguredIoPoint> Inputs { get; } = [];
    public ObservableCollection<ConfiguredIoPoint> Outputs { get; } = [];
    public ConfiguredIoPoint? SelectedOutput
    {
        get => _selectedOutput;
        set { if (value is not null && !Outputs.Contains(value)) return; if (SetProperty(ref _selectedOutput, value)) RefreshAccess(); }
    }
    public bool IsIoSupported => Session.Snapshot.DigitalIo.IsSupported;
    public bool HasInputs => Inputs.Count > 0;
    public bool HasOutputs => Outputs.Count > 0;
    private bool CanWrite => CanWritePoint(SelectedOutput);
    private IEnumerable<AsyncRelayCommand> Commands => [ConnectCommand, DisconnectCommand, RefreshCommand, SetOutputOnCommand, SetOutputOffCommand, ToggleOutputCommand, EmergencyStopCommand];
    #endregion

    #region 命令
    public RelayCommand ClearSearchCommand { get; }
    public RelayCommand ClearLogsCommand { get; }
    public AsyncRelayCommand ExportLogsCommand { get; }
    public AsyncRelayCommand ConnectCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand SetOutputOnCommand { get; }
    public AsyncRelayCommand SetOutputOffCommand { get; }
    public AsyncRelayCommand ToggleOutputCommand { get; }
    public AsyncRelayCommand EmergencyStopCommand { get; }
    #endregion

    #region 方法
    /// <summary>清空 IO 搜索条件，并由属性更新触发列表筛选。</summary>
    private void ClearSearch(object? parameter) => SearchText = string.Empty;

    /// <summary>搜索条件非空时才允许清空搜索。</summary>
    private bool CanExecuteClearSearch(object? parameter) => !string.IsNullOrEmpty(SearchText);

    private bool CanExecuteLogOperation(object? parameter) => Session.HasAccess(Permission) && _operationLogs.Count > 0;

    /// <summary>清空当前 IO 窗口的操作记录。</summary>
    private void ClearLogs(object? parameter)
    {
        if (!CanExecuteLogOperation(parameter)) return;
        _operationLogs.Clear();
        LogFeedback = string.Empty;
        NotifyLogsChanged();
    }

    private async Task ExportLogsAsync(object? parameter)
    {
        var path = await MotionLogFile.ExportAsync(parameter as string, "IoLog", _operationLogs);
        if (path is not null) LogFeedback = LanguageManager.GetString("Motion_LogExported") + path;
    }

    private void ReportExportLogsError(Exception error) =>
        LogFeedback = LanguageManager.GetString("Motion_LogExportFailed") + error.Message;

    /// <summary>具备 IO 控制权限且会话空闲时才允许普通操作。</summary>
    private bool CanExecuteNormalOperation(object? parameter) => Session.NormalAvailable(Permission);

    /// <summary>具备权限、会话空闲且尚未连接时才允许连接控制器。</summary>
    private bool CanExecuteConnect(object? parameter) => Session.NormalAvailable(Permission) && !Session.IsConnected;

    /// <summary>具备权限、会话空闲且已经连接时才允许断开控制器。</summary>
    private bool CanExecuteDisconnect(object? parameter) => Session.NormalAvailable(Permission) && Session.IsConnected;

    /// <summary>会话允许普通操作且所选输出点可写时才允许置位或复位。</summary>
    private bool CanExecuteWriteOutput(object? parameter) => Session.NormalAvailable(Permission) && CanWrite;

    /// <summary>具备 IO 控制权限且已连接时允许急停，不受普通操作忙碌状态限制。</summary>
    private bool CanExecuteEmergencyStop(object? parameter) => Session.HasAccess(Permission) && Session.IsConnected;

    /// <summary>会话允许普通操作且命令参数对应的输出点可写时才允许切换。</summary>
    private bool CanExecuteToggleOutput(object? parameter) => Session.NormalAvailable(Permission) &&
        parameter is ConfiguredIoPoint point && CanWritePoint(point);

    /// <summary>通过会话统一鉴权并执行控制器连接。</summary>
    private Task ExecuteConnectAsync(object? parameter) => Session.ExecuteAsync(Permission, Session.Manager.ConnectAsync);

    /// <summary>通过会话统一鉴权并断开控制器连接。</summary>
    private Task ExecuteDisconnectAsync(object? parameter) => Session.ExecuteAsync(Permission, Session.Manager.DisconnectAsync);

    /// <summary>通过会话重新读取 IO 配置与控制器运行状态。</summary>
    private Task ExecuteRefreshAsync(object? parameter)
    {
        return Session.ExecuteAsync(Permission, RefreshWithLogAsync);

        Task<MotionOperationResult> RefreshWithLogAsync(CancellationToken token) =>
            RecordOperationAsync("Motion_Refresh", "-", string.Empty, RefreshRuntimeDataAsync, token);
    }

    /// <summary>通过会话将所选输出点设为逻辑开启状态。</summary>
    private Task ExecuteSetOutputOnAsync(object? parameter) => Session.ExecuteAsync(Permission, SetOutputOnAsync);

    /// <summary>通过会话将所选输出点设为逻辑关闭状态。</summary>
    private Task ExecuteSetOutputOffAsync(object? parameter) => Session.ExecuteAsync(Permission, SetOutputOffAsync);

    /// <summary>以中断操作方式执行急停，允许在普通操作忙碌时下发。</summary>
    private Task ExecuteEmergencyStopAsync(object? parameter) => Session.ExecuteAsync(Permission, Session.Manager.EmergencyStopAsync, true);

    /// <summary>先加载并校验 IO 配置，成功后才回读控制器运行状态。</summary>
    private async Task<MotionOperationResult> RefreshRuntimeDataAsync(CancellationToken token)
    {
        if (!LoadConfiguration()) return MotionOperationResult.Failed(ConfigurationMessage);
        await Session.Manager.RefreshRuntimeDataAsync(token);
        return MotionOperationResult.Ok("Refreshed");
    }

    /// <summary>按所选输出点的反相配置，将逻辑开启转换为物理电平后下发。</summary>
    private Task<MotionOperationResult> SetOutputOnAsync(CancellationToken token) =>
        Session.Manager.WriteDigitalOutputAsync(SelectedOutput!.RuntimePointId!, !SelectedOutput.Configuration.Reverse, token);

    /// <summary>按所选输出点的反相配置，将逻辑关闭转换为物理电平后下发。</summary>
    private Task<MotionOperationResult> SetOutputOffAsync(CancellationToken token) =>
        Session.Manager.WriteDigitalOutputAsync(SelectedOutput!.RuntimePointId!, SelectedOutput.Configuration.Reverse, token);

    /// <summary>将输出切换命令的异常反馈为会话操作失败状态。</summary>
    private void ReportToggleOutputError(Exception error) => Session.SetStatus("Motion_Failed");

    /// <summary>快照或状态确认标记变化时重建 IO 行，并刷新所有操作命令状态。</summary>
    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(Session.Snapshot) or nameof(Session.IsStateConfirmed)) ReloadIo();
        RefreshAccess();
    }
    /// <summary>根据配置和当前快照重建输入、输出点映射，再应用页面筛选。</summary>
    private void ReloadIo()
    {
        _allInputs.Clear(); _allOutputs.Clear();
        AddConfiguredPoints(_inputConfiguration, DigitalIoDirection.Input, _allInputs);
        AddConfiguredPoints(_outputConfiguration, DigitalIoDirection.Output, _allOutputs);
        ApplyFilters();
        OnPropertyChanged(nameof(IsIoSupported));
    }
    /// <summary>从输入输出配置重建本地化分组，并尽量保留原选中分组。</summary>
    private void RebuildGroups()
    {
        var selected = SelectedGroup.Value;
        Groups.Clear(); Groups.Add(new(null, LanguageManager.GetString("Motion_IoAllGroups")));
        foreach (var group in _inputConfiguration.Concat(_outputConfiguration).Select(point => NormalizeGroup(point.Group))
                     .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(group => group, StringComparer.OrdinalIgnoreCase))
            Groups.Add(new(group, group.Length == 0 ? LanguageManager.GetString("Motion_IoUngrouped") : group));
        _selectedGroup = Groups.FirstOrDefault(group => string.Equals(group.Value, selected, StringComparison.OrdinalIgnoreCase)) ?? Groups[0];
        OnPropertyChanged(nameof(SelectedGroup));
    }
    /// <summary>将空白分组统一为空字符串，供未分组展示和筛选使用。</summary>
    private static string NormalizeGroup(string? group) => string.IsNullOrWhiteSpace(group) ? string.Empty : group;
    /// <summary>搜索非空时跨分组匹配点位信息，否则按所选分组筛选。</summary>
    private bool MatchesFilter(ConfiguredIoPoint point)
    {
        var query = SearchText.Trim();
        // 搜索直接匹配完整点位集合，不能先套用群组筛选，否则跨群组点位会丢失。
        if (query.Length > 0)
            return new[] { point.PointId, point.Configuration.Name, point.Configuration.Description, point.Configuration.Group, point.Configuration.Tube }
                .Any(value => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);
        return SelectedGroup.Value is null || string.Equals(NormalizeGroup(point.Configuration.Group), SelectedGroup.Value, StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>重建可见 IO 列表，保留仍可见的输出选择并更新数量及空列表提示。</summary>
    private void ApplyFilters()
    {
        var id = SelectedOutput?.PointId;
        Inputs.Clear(); Outputs.Clear();
        foreach (var point in _allInputs.Where(MatchesFilter)) Inputs.Add(point);
        foreach (var point in _allOutputs.Where(MatchesFilter)) Outputs.Add(point);
        // 不保留已被隐藏的操作目标；显示筛选不改变完整配置和控制卡状态。
        SelectedOutput = Outputs.FirstOrDefault(point => point.PointId == id) ?? Outputs.FirstOrDefault();
        OnPropertyChanged(nameof(HasInputs)); OnPropertyChanged(nameof(HasOutputs));
        OnPropertyChanged(nameof(FilterSummary)); OnPropertyChanged(nameof(InputEmptyMessage)); OnPropertyChanged(nameof(OutputEmptyMessage));
        RefreshAccess();
    }
    /// <summary>语言切换后重建分组标题并刷新筛选结果中的提示。</summary>
    private void OnLanguageChanged(object? sender, EventArgs args) { RebuildGroups(); ApplyFilters(); }
    /// <summary>确认点位位于当前输出列表、配置启用且映射和状态有效，同时控制器已连接并未急停。</summary>
    private bool CanWritePoint(ConfiguredIoPoint? point) => Session.IsConnected && Session.IsStateConfirmed && IsIoSupported &&
        point is { Direction: DigitalIoDirection.Output, IsMapped: true, Configuration.IsEnabled: true, Value: not null } &&
        Outputs.Contains(point) && !Session.Snapshot.EmergencyStopActive;

    /// <summary>校验点击的输出行，固定其地址和目标物理电平后通过会话执行切换。</summary>
    private async Task ToggleOutputAsync(object? parameter)
    {
        if (parameter is not ConfiguredIoPoint point || !CanWritePoint(point)) return;
        // 捕获点击行的地址与逻辑值，不用当前选中行推断目标，也不提前显示请求值。
        var logicalValue = !point.Value!.Value;
        var physicalValue = logicalValue != point.Configuration.Reverse;
        var pointId = point.PointId;
        var runtimePointId = point.RuntimePointId!;
        await Session.ExecuteAsync(Permission, ToggleWithLogAsync);

        Task<MotionOperationResult> ToggleWithLogAsync(CancellationToken token) =>
            RecordOperationAsync("Motion_IoToggle", pointId, $"{FormatValue(point.Value)} → {FormatValue(logicalValue)}",
                WriteClickedOutputAsync, token, ReadConfirmedValue);

        // 向本次点击行的固定运行地址写入已换算的物理电平。
        Task<MotionOperationResult> WriteClickedOutputAsync(CancellationToken token) =>
            Session.Manager.WriteDigitalOutputAsync(runtimePointId, physicalValue, token);

        // 使用未筛选的回读结果。筛选和选中项变化不影响本次日志归属。
        string ReadConfirmedValue() => FormatValue(_allOutputs.Find(output => output.PointId == pointId)?.Value);
    }

    private static string FormatValue(bool? value) => LanguageManager.GetString(value switch
    {
        true => "Motion_On",
        false => "Motion_Off",
        null => "Motion_IoUnknown"
    });

    /// <summary>记录请求与实际返回，保留异常原因并交由会话处理失效状态。</summary>
    private async Task<MotionOperationResult> RecordOperationAsync(string operationKey, string pointId, string request,
        Func<CancellationToken, Task<MotionOperationResult>> execute, CancellationToken token, Func<string>? readback = null)
    {
        var sequence = ++_operationSequence;
        var operation = LanguageManager.GetString(operationKey);
        Append("Motion_LogRequest", request);
        try
        {
            var result = await execute(token);
            var message = result.Success && readback is not null ? $"{readback()} · {result.Message}" : result.Message;
            Append(result.Success ? "Motion_LogSuccess" : "Motion_LogRejected", message);
            return result;
        }
        catch (OperationCanceledException)
        {
            Append("Motion_LogCancelled", LanguageManager.GetString("Motion_Cancelled"));
            throw;
        }
        catch (Exception error)
        {
            Append("Motion_LogException", error.Message);
            throw;
        }

        void Append(string stage, string message)
        {
            _operationLogs.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [#{sequence}] [{pointId}] {operation} · {LanguageManager.GetString(stage)} {message}");
            NotifyLogsChanged();
        }
    }

    private void NotifyLogsChanged()
    {
        OnPropertyChanged(nameof(LogText));
        ClearLogsCommand.RaiseCanExecuteChanged();
        ExportLogsCommand.RaiseCanExecuteChanged();
    }

    /// <summary>读取并校验现场 IO 配置，失败时清空页面配置并显示原因。</summary>
    private bool LoadConfiguration()
    {
        try
        {
            // 页面只读取既有配置；缺失或损坏不能用控制卡默认点位代替现场配置。
            if (!File.Exists(_configuration.InputConfigPath)) throw new IOException($"IO 配置文件不存在：{_configuration.InputConfigPath}");
            if (!File.Exists(_configuration.OutputConfigPath)) throw new IOException($"IO 配置文件不存在：{_configuration.OutputConfigPath}");
            var inputs = _configuration.LoadInputs();
            var outputs = _configuration.LoadOutputs();
            ValidateConfiguration(inputs);
            ValidateConfiguration(outputs);
            _inputConfiguration = inputs;
            _outputConfiguration = outputs;
            ConfigurationMessage = string.Empty;
            RebuildGroups();
            ReloadIo();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _inputConfiguration = [];
            _outputConfiguration = [];
            ConfigurationMessage = "IO 配置加载失败：" + exception.Message;
            RebuildGroups();
            ReloadIo();
            return false;
        }
    }
    /// <summary>校验点位及编号非空且编号唯一，不满足要求时抛出配置读取异常。</summary>
    private static void ValidateConfiguration(List<IoPointConfiguration> points)
    {
        if (points.Any(point => point is null || string.IsNullOrWhiteSpace(point.Id)) ||
            points.Select(point => point.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != points.Count)
            throw new IOException("IO 配置包含空点位、空编号或重复编号。");
    }
    /// <summary>按方向、编号和控制器唯一关联配置与运行点，仅在状态可信时显示逻辑值。</summary>
    private void AddConfiguredPoints(IEnumerable<IoPointConfiguration> configurations, DigitalIoDirection direction,
        ICollection<ConfiguredIoPoint> target)
    {
        foreach (var configuration in configurations)
        {
            // 只按方向和完整编号匹配，禁止按列表位置或名称猜测真实输出地址。
            var matches = Session.Snapshot.DigitalIo.Points.Where(point => point.Direction == direction &&
                string.Equals(point.PointId, configuration.Id, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrEmpty(point.ControllerId) || string.Equals(point.ControllerId, configuration.ControllerId?.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
            var runtime = matches.Length == 1 ? matches[0] : null;
            target.Add(new ConfiguredIoPoint
            {
                Configuration = configuration,
                Direction = direction,
                RuntimePointId = runtime?.PointId,
                Value = runtime is not null && IsIoSupported && Session.IsConnected && Session.IsStateConfirmed
                    ? runtime.Value != configuration.Reverse : null
            });
        }
    }
    /// <summary>根据当前会话和点位状态重新评估 IO 操作命令的可用性。</summary>
    public void RefreshAccess()
    {
        foreach (var command in Commands) command.RaiseCanExecuteChanged();
        ClearLogsCommand.RaiseCanExecuteChanged();
        ExportLogsCommand.RaiseCanExecuteChanged();
    }
    /// <summary>解除会话与语言事件订阅，避免已退出页面继续响应更新。</summary>
    public void Dispose()
    {
        Session.PropertyChanged -= OnSessionChanged;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }
    #endregion
}
