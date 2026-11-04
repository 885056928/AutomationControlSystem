using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Mvvm;
using Microsoft.Win32;
using Tool.Services;

namespace Tool.ViewModels;

/// <summary>按轴名称维护独立速度文件，草稿保存前不影响文件或设备。</summary>
public sealed class SpeedConfigViewModel : ObservableObject
{
    public SpeedConfigViewModel(string? machineDirectory = null)
    {
        _configFilePath = Path.Combine(machineDirectory ?? ToolConfigPaths.MachineDirectory, "AxisConfig.json");
        BrowseCommand = new RelayCommand(
            ExecuteBrowse,
            CanBrowse);
        LoadCommand = new RelayCommand(
            ExecuteLoad,
            CanLoad);
        EditCommand = new RelayCommand(
            ExecuteEdit,
            CanEdit);
        SaveCommand = new RelayCommand(
            ExecuteSave,
            CanSave);
        CancelCommand = new RelayCommand(
            ExecuteCancel,
            CanCancel);

        _commands.AddRange([
            BrowseCommand,
            LoadCommand,
            EditCommand,
            SaveCommand,
            CancelCommand,
        ]);
    }

    #region 属性
    private readonly List<RelayCommand> _commands = [];
    private AxisSpeedConfigService? _service;
    private AxisConfiguration? _selectedAxis;
    private string _configFilePath;
    private string _axisPath = string.Empty, _axisText = string.Empty;
    private string _loadedPath = string.Empty, _sourcePath = string.Empty;
    private string? _namedText, _sourceText;
    private string _selectedGroup = "回原";
    private string _statusMessage = "请选择轴清单文件，按轴名称维护速度参数。";
    private bool _isEditing, _canEdit;
    public ObservableCollection<AxisConfiguration> Axes { get; } = [];
    public ObservableCollection<SpeedParameterViewModel> Fields { get; } = [];
    public IReadOnlyList<string> Groups { get; } = ["回原", "相对运动", "绝对运动", "速度运动", "Jog"];
    public IEnumerable<SpeedParameterViewModel> SelectedFields => Fields.Where(parameter => parameter.Group == SelectedGroup);
    public string SelectedGroup
    {
        get => _selectedGroup;
        set { if (Groups.Contains(value) && SetProperty(ref _selectedGroup, value)) OnPropertyChanged(nameof(SelectedFields)); }
    }
    public string ConfigFilePath { get => _configFilePath; set { if (CanNavigate && SetProperty(ref _configFilePath, value)) RefreshCommands(); } }
    public AxisConfiguration? SelectedAxis
    {
        get => _selectedAxis;
        set
        {
            if (!CanNavigate || (value is not null && !Axes.Contains(value))) return;
            if (SetProperty(ref _selectedAxis, value)) Attempt(LoadAxis);
        }
    }
    public bool IsEditing => _isEditing;
    public bool CanNavigate => !IsEditing;
    public string LoadedPath => _loadedPath;
    public string SourcePath => _sourcePath;
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    #endregion

    #region 命令
    public RelayCommand BrowseCommand { get; }
    public RelayCommand LoadCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }
    #endregion

    #region 方法
    /// <summary>允许导航时重新读取轴清单和速度参数；编辑期间保留当前草稿。</summary>
    public void LoadExisting()
    {
        // 重新进入时读取磁盘最新参数；正在编辑时保留草稿，不能被后台文件覆盖。
        if (CanNavigate) LoadCommand.Execute(null);
    }
    // RelayCommand.Execute 不会自动检查可用条件，直接调用命令时也要保持原有的状态限制。
    /// <summary>确认当前允许选择文件后打开文件选择入口。</summary>
    private void ExecuteBrowse(object? parameter)
    {
        if (!CanBrowse(parameter)) return;
        Attempt(Browse);
    }

    /// <summary>判断当前未编辑速度参数，允许切换轴清单文件。</summary>
    private bool CanBrowse(object? parameter) => CanNavigate;

    /// <summary>确认允许导航且已填写轴清单路径后重新加载轴与速度参数。</summary>
    private void ExecuteLoad(object? parameter)
    {
        if (!CanLoad(parameter)) return;
        Attempt(Load);
    }

    /// <summary>判断当前未编辑速度参数且已填写轴清单路径。</summary>
    private bool CanLoad(object? parameter) => CanNavigate && !string.IsNullOrWhiteSpace(ConfigFilePath);

    /// <summary>确认当前轴的参数已成功加载后进入编辑模式。</summary>
    private void ExecuteEdit(object? parameter)
    {
        if (!CanEdit(parameter)) return;
        Attempt(BeginEdit);
    }

    /// <summary>判断当前未编辑且所选轴的速度参数已成功加载。</summary>
    private bool CanEdit(object? parameter) => CanNavigate && _canEdit;

    /// <summary>仅在编辑期间执行校验和保存，并统一报告操作错误。</summary>
    private void ExecuteSave(object? parameter)
    {
        if (!CanSave(parameter)) return;
        Attempt(Save);
    }

    /// <summary>判断当前是否正在编辑速度参数。</summary>
    private bool CanSave(object? parameter) => IsEditing;

    /// <summary>仅在编辑期间放弃草稿并恢复浏览状态。</summary>
    private void ExecuteCancel(object? parameter)
    {
        if (!CanCancel(parameter)) return;
        Attempt(Cancel);
    }

    /// <summary>判断当前是否允许取消编辑。</summary>
    private bool CanCancel(object? parameter) => IsEditing;

    /// <summary>启用全部速度参数组的编辑，提示空白数值代表未配置。</summary>
    private void BeginEdit()
    {
        SetEditing(true);
        StatusMessage = "编辑全部参数组后保存；空白数值表示未配置。";
    }

    /// <summary>退出编辑并重新读取所选轴参数，丢弃尚未保存的输入文本。</summary>
    private void Cancel()
    {
        SetEditing(false);
        LoadAxis();
        StatusMessage = _canEdit ? "已取消编辑，文件未修改。" : StatusMessage;
    }

    /// <summary>执行速度配置操作，将预期的文件或参数错误显示为状态消息。</summary>
    private void Attempt(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            StatusMessage = "操作失败：" + error.Message;
        }
    }

    /// <summary>选择已有轴清单文件，确认后立即加载轴及对应速度参数。</summary>
    private void Browse()
    {
        var dialog = new OpenFileDialog { Title = "选择轴清单文件", Filter = "轴清单 (*.json)|*.json", CheckFileExists = true,
            FileName = Path.GetFileName(ConfigFilePath), InitialDirectory = Path.GetDirectoryName(ConfigFilePath) };
        if (dialog.ShowDialog() == true) { ConfigFilePath = dialog.FileName; Load(); }
    }
    /// <summary>校验轴清单及速度文件名称，成功后尽量恢复同一轴并加载其参数。</summary>
    private void Load()
    {
        var previousAxis = string.Equals(_axisPath, Path.GetFullPath(ConfigFilePath), StringComparison.OrdinalIgnoreCase) ? SelectedAxis : null;
        _sourcePath = string.Empty; OnPropertyChanged(nameof(SourcePath));
        _service = null; _canEdit = false; _selectedAxis = null; Axes.Clear(); Fields.Clear(); _loadedPath = string.Empty;
        NotifyFields(); OnPropertyChanged(nameof(SelectedAxis)); OnPropertyChanged(nameof(LoadedPath)); RefreshCommands();
        if (!File.Exists(ConfigFilePath)) throw new IOException("轴清单文件不存在，请选择已有文件。");
        var path = Path.GetFullPath(ConfigFilePath);
        var before = File.ReadAllText(path);
        var axes = new AxisConfigService(null, path).Load();
        var service = new AxisSpeedConfigService(Path.GetDirectoryName(path));
        if (axes.Any(axis => axis is null || axis.AxisNo < 0 || string.IsNullOrWhiteSpace(axis.AxisName)) ||
            axes.Select(axis => axis.AxisNo).Distinct().Count() != axes.Count ||
            axes.Select(axis => axis.AxisName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != axes.Count)
            throw new IOException("轴清单包含空轴、无效编号、空名称或重复编号/名称。");
        foreach (var axis in axes) service.GetConfigPath(axis.AxisName);
        if (before != File.ReadAllText(path)) throw new IOException("读取期间轴清单发生变化，请重新加载。");
        _service = service; _axisPath = path; _axisText = before;
        foreach (var axis in axes) Axes.Add(axis);
        SelectedAxis = Axes.FirstOrDefault(axis => axis.AxisNo == previousAxis?.AxisNo && axis.AxisName == previousAxis.AxisName) ?? Axes.FirstOrDefault();
        if (axes.Count == 0) StatusMessage = "轴清单为空，请先在轴配置页面维护轴。";
    }
    /// <summary>只读加载所选轴的命名或旧版速度文件，记录来源快照并生成编辑字段。</summary>
    private void LoadAxis()
    {
        _canEdit = false; Fields.Clear(); _sourcePath = string.Empty; OnPropertyChanged(nameof(SourcePath)); _loadedPath = string.Empty; NotifyFields(); OnPropertyChanged(nameof(LoadedPath)); RefreshCommands();
        if (_service is null || SelectedAxis is null) return;
        _loadedPath = _service.GetConfigPath(SelectedAxis.AxisName);
        OnPropertyChanged(nameof(LoadedPath));
        _namedText = ReadText(_loadedPath);
        var legacy = Path.Combine(_service.DirectoryPath, "Axis" + SelectedAxis.AxisNo.ToString(CultureInfo.InvariantCulture) + "Speed.json");
        _sourcePath = _namedText is null && File.Exists(legacy) ? legacy : _loadedPath;
        _sourceText = ReadText(_sourcePath);
        OnPropertyChanged(nameof(SourcePath));
        // 只读加载，不因切换轴而创建、迁移或保存速度文件；首次保存才创建目标文件。
        var configuration = _service.Load(SelectedAxis, readOnly: true);
        if (_namedText != ReadText(_loadedPath) || _sourceText != ReadText(_sourcePath))
            throw new IOException("读取期间速度文件发生变化，请重新加载。");
        BuildFields(configuration); _canEdit = true; RefreshCommands();
        StatusMessage = _sourceText is null
            ? $"{SelectedAxis.AxisName} 的速度文件尚不存在，当前显示未配置；保存时创建。"
            : $"已从 {Path.GetFileName(_sourcePath)} 读取参数；点击修改编辑，未配置项保留为空。";
    }
    /// <summary>解析全部参数组并检查轴清单和速度文件未被外部修改，保存后重新加载参数。</summary>
    private void Save()
    {
        // 完整解析全部参数组后再写文件，不能只保存当前可见的一组或忽略非法文本。
        if (ReadText(_axisPath) != _axisText || ReadText(_loadedPath) != _namedText || ReadText(_sourcePath) != _sourceText)
            throw new IOException("轴清单或速度文件已被其他程序修改，请取消编辑并重新加载。");
        // 保留 Main 保存的独立 Jog、往复曲线；Tool 的旧 Jog 速度入口同步更新完整曲线的运行速度。
        var candidate = _service!.Load(SelectedAxis!, readOnly: true);
        foreach (var field in Fields) field.Apply(candidate);
        if (candidate.Jog is not null) candidate.Jog.Velocity = candidate.JogVelocity;
        _service!.Save(candidate);
        SetEditing(false); ConfigFilePath = _axisPath; LoadAxis(); StatusMessage = "轴速度参数已保存。";
    }
    /// <summary>按回原、运动和 Jog 分组生成参数字段及各自的写回校验逻辑。</summary>
    private void BuildFields(AxisSpeedConfiguration configuration)
    {
        AddNumber("回原", "Home.Mode", "回原模式", configuration.Home.Mode, (target, value) =>
        {
            if (value.HasValue && (decimal.Truncate(value.Value) != value || value < int.MinValue || value > int.MaxValue))
                throw new ArgumentException("回原模式必须为整数。");
            target.Home.Mode = value.HasValue ? (int)value.Value : null;
        });
        AddNumber("回原", "Home.SearchVelocity", "搜索速度", configuration.Home.SearchVelocity, (c, v) => c.Home.SearchVelocity = v);
        AddNumber("回原", "Home.CrawlVelocity", "爬行速度", configuration.Home.CrawlVelocity, (c, v) => c.Home.CrawlVelocity = v);
        AddNumber("回原", "Home.Acceleration", "加速度", configuration.Home.Acceleration, (c, v) => c.Home.Acceleration = v);
        AddNumber("回原", "Home.Jerk", "变加速度", configuration.Home.Jerk, (c, v) => c.Home.Jerk = v);
        AddNumber("回原", "Home.Offset", "回原偏移", configuration.Home.Offset, (c, v) => c.Home.Offset = v);
        Fields.Add(new("回原", "Home.ClearPositionAfterHome", "回原后是否清除坐标", configuration.Home.ClearPositionAfterHome is null ? "未配置" : configuration.Home.ClearPositionAfterHome.Value ? "是" : "否",
            (c, v) => c.Home.ClearPositionAfterHome = v switch { "未配置" => null, "是" => true, "否" => false, _ => throw new ArgumentException("请选择是否清除坐标。") }, true));
        AddMotion("相对运动", "Relative", configuration.Relative, c => c.Relative);
        AddMotion("绝对运动", "Absolute", configuration.Absolute, c => c.Absolute);
        AddMotion("速度运动", "Velocity", configuration.Velocity, c => c.Velocity);
        AddNumber("Jog", "JogVelocity", "Jog 速度", configuration.JogVelocity, (c, v) => c.JogVelocity = v);
        NotifyFields();
    }
    /// <summary>为指定运动参数组添加速度、加减速及变加速度字段。</summary>
    private void AddMotion(string group, string key, AxisMotionConfiguration motion, Func<AxisSpeedConfiguration, AxisMotionConfiguration> select)
    {
        AddNumber(group, key + ".Velocity", "运行速度", motion.Velocity, (c, v) => select(c).Velocity = v);
        AddNumber(group, key + ".StartVelocity", "启动速度", motion.StartVelocity, (c, v) => select(c).StartVelocity = v);
        AddNumber(group, key + ".StopVelocity", "停止速度", motion.StopVelocity, (c, v) => select(c).StopVelocity = v);
        AddNumber(group, key + ".Acceleration", "加速度", motion.Acceleration, (c, v) => select(c).Acceleration = v);
        AddNumber(group, key + ".Deceleration", "减速度", motion.Deceleration, (c, v) => select(c).Deceleration = v);
        AddNumber(group, key + ".AccelerationJerk", "加速段变加速度", motion.AccelerationJerk, (c, v) => select(c).AccelerationJerk = v);
        AddNumber(group, key + ".DecelerationJerk", "减速段变加速度", motion.DecelerationJerk, (c, v) => select(c).DecelerationJerk = v);
    }
    /// <summary>创建保留原始文本的数值字段，写回时按当前区域解析且不接受千分位。</summary>
    private void AddNumber(string group, string key, string title, decimal? value, Action<AxisSpeedConfiguration, decimal?> assign)
    {
        Fields.Add(new(group, key, title, value?.ToString(CultureInfo.CurrentCulture) ?? string.Empty, (target, text) =>
        {
            if (string.IsNullOrWhiteSpace(text)) { assign(target, null); return; }
            // 不接受千分位，避免把误输入的小数分隔符当成分组符后保存为不同数量级。
            if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                    CultureInfo.CurrentCulture, out var number)) throw new ArgumentException(group + "的" + title + "必须为有效数字，留空表示未配置。");
            assign(target, number);
        }));
    }
    /// <summary>读取现有文件文本；文件不存在时返回空值，用于区分尚未创建的配置。</summary>
    private static string? ReadText(string path) => File.Exists(path) ? File.ReadAllText(path) : null;
    /// <summary>通知当前参数组的可见字段集合已更新。</summary>
    private void NotifyFields() => OnPropertyChanged(nameof(SelectedFields));
    /// <summary>切换速度参数编辑状态，并同步导航权限和命令可用性。</summary>
    private void SetEditing(bool value)
    {
        _isEditing = value; OnPropertyChanged(nameof(IsEditing)); OnPropertyChanged(nameof(CanNavigate)); RefreshCommands();
    }
    /// <summary>通知所有维护命令重新计算可执行状态。</summary>
    private void RefreshCommands() { foreach (var command in _commands) command.RaiseCanExecuteChanged(); }
    #endregion
}
