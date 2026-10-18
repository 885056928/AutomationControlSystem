using System.Collections.ObjectModel;
using System.ComponentModel;
using Common.Mvvm;
using BasicConfig.Models;
using BasicConfig.Services;
using Pages.Models;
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
    public AsyncRelayCommand ConnectCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand SetOutputOnCommand { get; }
    public AsyncRelayCommand SetOutputOffCommand { get; }
    public AsyncRelayCommand ToggleOutputCommand { get; }
    public AsyncRelayCommand EmergencyStopCommand { get; }
    #endregion

    #region 方法
    private void ClearSearch(object? parameter) => SearchText = string.Empty;

    private bool CanExecuteClearSearch(object? parameter) => !string.IsNullOrEmpty(SearchText);

    private bool CanExecuteNormalOperation(object? parameter) => Session.NormalAvailable(Permission);

    private bool CanExecuteConnect(object? parameter) => Session.NormalAvailable(Permission) && !Session.IsConnected;

    private bool CanExecuteDisconnect(object? parameter) => Session.NormalAvailable(Permission) && Session.IsConnected;

    private bool CanExecuteWriteOutput(object? parameter) => Session.NormalAvailable(Permission) && CanWrite;

    private bool CanExecuteEmergencyStop(object? parameter) => Session.HasAccess(Permission) && Session.IsConnected;

    private bool CanExecuteToggleOutput(object? parameter) => Session.NormalAvailable(Permission) &&
        parameter is ConfiguredIoPoint point && CanWritePoint(point);

    private Task ExecuteConnectAsync(object? parameter) => Session.ExecuteAsync(Permission, Session.Manager.ConnectAsync);

    private Task ExecuteDisconnectAsync(object? parameter) => Session.ExecuteAsync(Permission, Session.Manager.DisconnectAsync);

    private Task ExecuteRefreshAsync(object? parameter) => Session.ExecuteAsync(Permission, RefreshRuntimeDataAsync);

    private Task ExecuteSetOutputOnAsync(object? parameter) => Session.ExecuteAsync(Permission, SetOutputOnAsync);

    private Task ExecuteSetOutputOffAsync(object? parameter) => Session.ExecuteAsync(Permission, SetOutputOffAsync);

    private Task ExecuteEmergencyStopAsync(object? parameter) => Session.ExecuteAsync(Permission, Session.Manager.EmergencyStopAsync, true);

    private async Task<MotionOperationResult> RefreshRuntimeDataAsync(CancellationToken token)
    {
        if (!LoadConfiguration()) return MotionOperationResult.Failed(ConfigurationMessage);
        await Session.Manager.RefreshRuntimeDataAsync(token);
        return MotionOperationResult.Ok("Refreshed");
    }

    private Task<MotionOperationResult> SetOutputOnAsync(CancellationToken token) =>
        Session.Manager.WriteDigitalOutputAsync(SelectedOutput!.RuntimePointId!, !SelectedOutput.Configuration.Reverse, token);

    private Task<MotionOperationResult> SetOutputOffAsync(CancellationToken token) =>
        Session.Manager.WriteDigitalOutputAsync(SelectedOutput!.RuntimePointId!, SelectedOutput.Configuration.Reverse, token);

    private void ReportToggleOutputError(Exception error) => Session.SetStatus("Motion_Failed");

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(Session.Snapshot) or nameof(Session.IsStateConfirmed)) ReloadIo();
        RefreshAccess();
    }
    private void ReloadIo()
    {
        _allInputs.Clear(); _allOutputs.Clear();
        AddConfiguredPoints(_inputConfiguration, DigitalIoDirection.Input, _allInputs);
        AddConfiguredPoints(_outputConfiguration, DigitalIoDirection.Output, _allOutputs);
        ApplyFilters();
        OnPropertyChanged(nameof(IsIoSupported));
    }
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
    private static string NormalizeGroup(string? group) => string.IsNullOrWhiteSpace(group) ? string.Empty : group;
    private bool MatchesFilter(ConfiguredIoPoint point)
    {
        var query = SearchText.Trim();
        // 搜索直接匹配完整点位集合，不能先套用群组筛选，否则跨群组点位会丢失。
        if (query.Length > 0)
            return new[] { point.PointId, point.Configuration.Name, point.Configuration.Description, point.Configuration.Group, point.Configuration.Tube }
                .Any(value => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);
        return SelectedGroup.Value is null || string.Equals(NormalizeGroup(point.Configuration.Group), SelectedGroup.Value, StringComparison.OrdinalIgnoreCase);
    }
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
    private void OnLanguageChanged(object? sender, EventArgs args) { RebuildGroups(); ApplyFilters(); }
    private bool CanWritePoint(ConfiguredIoPoint? point) => Session.IsConnected && Session.IsStateConfirmed && IsIoSupported &&
        point is { Direction: DigitalIoDirection.Output, IsMapped: true, Configuration.IsEnabled: true, Value: not null } &&
        Outputs.Contains(point) && !Session.Snapshot.EmergencyStopActive;

    private async Task ToggleOutputAsync(object? parameter)
    {
        if (parameter is not ConfiguredIoPoint point || !CanWritePoint(point)) return;
        // 捕获点击行的地址与逻辑值，不用当前选中行推断目标，也不提前显示请求值。
        var logicalValue = !point.Value!.Value;
        var physicalValue = logicalValue != point.Configuration.Reverse;
        await Session.ExecuteAsync(Permission, WriteClickedOutputAsync);

        Task<MotionOperationResult> WriteClickedOutputAsync(CancellationToken token) =>
            Session.Manager.WriteDigitalOutputAsync(point.RuntimePointId!, physicalValue, token);
    }

    private bool LoadConfiguration()
    {
        try
        {
            // 页面只读取既有配置；缺失或损坏不能用控制卡默认点位代替现场配置。
            if (!File.Exists(_configuration.InputConfigPath)) throw new IOException($"IO 配置文件不存在：{_configuration.InputConfigPath}");
            if (!File.Exists(_configuration.OutputConfigPath)) throw new IOException($"IO 配置文件不存在：{_configuration.OutputConfigPath}");
            var inputs = _configuration.LoadInputs();
            var outputs = _configuration.LoadOutputs();
            ValidateConfiguration(inputs); ValidateConfiguration(outputs);
            _inputConfiguration = inputs; _outputConfiguration = outputs;
            ConfigurationMessage = string.Empty;
            RebuildGroups(); ReloadIo();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _inputConfiguration = []; _outputConfiguration = [];
            ConfigurationMessage = "IO 配置加载失败：" + exception.Message;
            RebuildGroups(); ReloadIo();
            return false;
        }
    }
    private static void ValidateConfiguration(List<IoPointConfiguration> points)
    {
        if (points.Any(point => point is null || string.IsNullOrWhiteSpace(point.Id)) ||
            points.Select(point => point.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != points.Count)
            throw new IOException("IO 配置包含空点位、空编号或重复编号。");
    }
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
    public void RefreshAccess() { foreach (var command in Commands) command.RaiseCanExecuteChanged(); }
    public void Dispose()
    {
        Session.PropertyChanged -= OnSessionChanged;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }
    #endregion
}
