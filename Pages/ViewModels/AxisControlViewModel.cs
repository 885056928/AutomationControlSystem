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
using Pages.Models;

namespace Pages.ViewModels;

public sealed class AxisControlViewModel : ObservableObject, IDisposable
{
    #region 属性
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
        set { if (value is not null && Groups.Contains(value) && SetProperty(ref _selectedGroup, value)) ApplyFilters(); }
    }
    public MotionGroupOption SelectedSpeedGroup
    {
        get => _selectedSpeedGroup;
        set { if (value is not null && SpeedGroups.Contains(value) && SetProperty(ref _selectedSpeedGroup, value)) OnPropertyChanged(nameof(VisibleSpeedParameters)); }
    }
    public string SearchText
    {
        get => _searchText;
        set { if (SetProperty(ref _searchText, value)) { ApplyFilters(); ClearSearchCommand.RaiseCanExecuteChanged(); } }
    }
    public ConfiguredAxis? SelectedConfiguredAxis
    {
        get => _selectedConfiguredAxis;
        set
        {
            if (_updatingRows || (value is not null && !ConfiguredAxes.Contains(value))) return;
            var previous = _selectedConfiguredAxis?.AxisName;
            // 快照重建会产生值相等的新行；选择器必须持有当前集合中的实例，才能持续显示选中边框。
            if (ReferenceEquals(_selectedConfiguredAxis, value)) return;
            _selectedConfiguredAxis = value;
            OnPropertyChanged(nameof(SelectedConfiguredAxis));
            SetProperty(ref _selectedAxis, value?.Runtime, nameof(SelectedAxis));
            if (previous != value?.AxisName) LoadSpeedParameters();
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
    public string Velocity { get => _velocity; set => SetProperty(ref _velocity, value); }
    public bool HasAxes => ConfiguredAxes.Count > 0;
    private bool CanAxis => Session.IsConnected && Session.IsStateConfirmed && SelectedConfiguredAxis is { IsMapped: true } && SelectedAxis is not null;
    private bool CanMove => CanAxis && SelectedAxis!.IsEnabled && !Session.Snapshot.EmergencyStopActive;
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
    public AsyncRelayCommand StopCommand { get; }
    public AsyncRelayCommand EmergencyStopCommand { get; }
    #endregion

    #region 方法
    public AxisControlViewModel(MotionControlSessionViewModel session, AxisConfigService? configuration = null)
    {
        Session = session;
        _configuration = configuration ?? new AxisConfigService();
        _speeds = new AxisSpeedConfigService(Path.GetDirectoryName(_configuration.ConfigPath));
        ClearSearchCommand = new RelayCommand(_ => SearchText = string.Empty, _ => !string.IsNullOrEmpty(SearchText));
        RebuildSpeedGroups();
        ConnectCommand = Add(token => Session.Manager.ConnectAsync(token), () => !Session.IsConnected);
        DisconnectCommand = Add(token => Session.Manager.DisconnectAsync(token), () => Session.IsConnected);
        RefreshCommand = new AsyncRelayCommand(_ => { LoadConfiguration(); LoadSpeedParameters(); return Session.RefreshAsync(Permission); }, _ => Session.NormalAvailable(Permission), ex => Session.SetStatus("Motion_Failed"));
        _commands.Add(RefreshCommand);
        EnableCommand = Add(token => Session.Manager.EnableAxisAsync(SelectedAxis!.AxisId, true, token), () => CanAxis && !Session.Snapshot.EmergencyStopActive);
        DisableCommand = Add(token => Session.Manager.EnableAxisAsync(SelectedAxis!.AxisId, false, token), () => CanAxis);
        HomeCommand = Add(token => Session.Manager.HomeAsync(SelectedAxis!.AxisId, token), () => CanMove);
        MoveAbsoluteCommand = Add(token => MoveAsync(false, token), () => CanMove);
        MoveRelativeCommand = Add(token => MoveAsync(true, token), () => CanMove);
        StopCommand = Add(token => Session.Manager.StopAsync(SelectedAxis!.AxisId, token), () => Session.IsConnected && SelectedConfiguredAxis is { IsMapped: true } && SelectedAxis is not null, true);
        EmergencyStopCommand = Add(token => Session.Manager.EmergencyStopAsync(token), () => Session.IsConnected, true);
        Session.PropertyChanged += OnSessionChanged;
        LanguageManager.LanguageChanged += OnLanguageChanged;
        LoadConfiguration();
        ReloadAxes();
    }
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
        if (args.PropertyName is nameof(Session.Snapshot) or nameof(Session.IsStateConfirmed)) ReloadAxes();
        RefreshAccess();
    }
    private void ReloadAxes()
    {
        Axes.Clear();
        foreach (var axis in Session.Snapshot.Axes) Axes.Add(axis);
        RebuildConfiguredAxes();
    }
    private void RebuildConfiguredAxes()
    {
        _allConfiguredAxes.Clear();
        foreach (var configuration in AxisParameters)
        {
            // AxisId 是驱动返回的逻辑标识，只与轴名称唯一匹配，禁止按列表位置或编号猜测地址。
            var matches = Session.Snapshot.Axes.Where(axis => string.Equals(axis.AxisId, configuration.AxisName, StringComparison.OrdinalIgnoreCase)).ToArray();
            _allConfiguredAxes.Add(new ConfiguredAxis { Configuration = configuration, Runtime = matches.Length == 1 ? matches[0] : null,
                IsStateConfirmed = Session.IsConnected && Session.IsStateConfirmed });
        }
        ApplyFilters();
    }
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
    private bool MatchesFilter(ConfiguredAxis axis)
    {
        var query = SearchText.Trim();
        if (query.Length > 0)
            return new[] { axis.AxisName, axis.Description, axis.Group, axis.Type, axis.AxisNo.ToString(CultureInfo.InvariantCulture) }
                .Any(value => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);
        return SelectedGroup.Value is null || string.Equals(string.IsNullOrWhiteSpace(axis.Group) ? string.Empty : axis.Group, SelectedGroup.Value, StringComparison.OrdinalIgnoreCase);
    }
    private void ApplyFilters()
    {
        var name = SelectedConfiguredAxis?.AxisName;
        _updatingRows = true;
        try
        {
            ConfiguredAxes.Clear();
            foreach (var axis in _allConfiguredAxes.Where(MatchesFilter)) ConfiguredAxes.Add(axis);
        }
        finally { _updatingRows = false; }
        // 筛选隐藏当前轴后清空选择，不能自动把现有位置输入指向另一根轴。
        SelectedConfiguredAxis = ConfiguredAxes.FirstOrDefault(axis => axis.AxisName == name);
        OnPropertyChanged(nameof(SelectedConfiguredAxis));
        OnPropertyChanged(nameof(HasAxes)); OnPropertyChanged(nameof(FilterSummary)); RefreshAccess();
    }
    private void RebuildSpeedGroups()
    {
        var selected = SelectedSpeedGroup.Value;
        SpeedGroups.Clear();
        foreach (var key in new[] { "Home", "Relative", "Absolute", "Velocity", "Jog" })
            SpeedGroups.Add(new(key, LanguageManager.GetString("Motion_SpeedGroup_" + key)));
        _selectedSpeedGroup = SpeedGroups.FirstOrDefault(group => group.Value == selected) ?? SpeedGroups[0];
        OnPropertyChanged(nameof(SelectedSpeedGroup)); OnPropertyChanged(nameof(VisibleSpeedParameters));
    }
    private void LoadSpeedParameters()
    {
        SpeedParameters.Clear(); SpeedConfigurationMessage = string.Empty; SpeedConfigPath = string.Empty;
        OnPropertyChanged(nameof(VisibleSpeedParameters));
        if (SelectedConfiguredAxis is null) return;
        try
        {
            var axis = SelectedConfiguredAxis.Configuration;
            SpeedConfigPath = _speeds.GetConfigPath(axis.AxisName);
            var exists = File.Exists(SpeedConfigPath);
            var speed = _speeds.Load(axis, readOnly: true);
            AddSpeed("Home", "Home.Mode", "Motion_HomeMode", speed.Home.Mode);
            AddSpeed("Home", "Home.SearchVelocity", "Motion_HomeSearchVelocity", speed.Home.SearchVelocity);
            AddSpeed("Home", "Home.CrawlVelocity", "Motion_HomeCrawlVelocity", speed.Home.CrawlVelocity);
            AddSpeed("Home", "Home.Acceleration", "Motion_SpeedAcceleration", speed.Home.Acceleration);
            AddSpeed("Home", "Home.Jerk", "Motion_HomeJerk", speed.Home.Jerk);
            AddSpeed("Home", "Home.Offset", "Motion_HomeOffset", speed.Home.Offset);
            AddSpeed("Home", "Home.ClearPositionAfterHome", "Motion_HomeClearPosition", speed.Home.ClearPositionAfterHome);
            AddMotionSpeed("Relative", speed.Relative); AddMotionSpeed("Absolute", speed.Absolute); AddMotionSpeed("Velocity", speed.Velocity);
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
            SpeedConfigurationMessage = LanguageManager.GetString("Motion_SpeedLoadFailed") + error.Message;
        }
        OnPropertyChanged(nameof(VisibleSpeedParameters));
    }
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
    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        RebuildGroups(); RebuildSpeedGroups(); RebuildConfiguredAxes(); LoadSpeedParameters();
    }
    public void RefreshAccess() { foreach (var command in _commands) command.RaiseCanExecuteChanged(); }
    public void Dispose()
    {
        Session.PropertyChanged -= OnSessionChanged;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }
    #endregion
}
