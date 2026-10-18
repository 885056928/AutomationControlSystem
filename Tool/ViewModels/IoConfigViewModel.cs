using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Mvvm;
using Microsoft.Win32;
using Tool.Services;

namespace Tool.ViewModels;

/// <summary>IO 文件维护；列表仅显示已保存值，编辑草稿不会提前写入配置。</summary>
public sealed class IoConfigViewModel : ObservableObject
{
    public IoConfigViewModel(string? machineDirectory = null)
    {
        _configFilePath = Path.Combine(machineDirectory ?? ToolConfigPaths.MachineDirectory, "InputConfig.json");
        // 仅过滤显示视图，保存和删除仍使用完整 Points 集合，避免遗漏未匹配的点位。
        PointsView = new ListCollectionView(Points) { Filter = MatchesSearch };
        ClearSearchCommand = new RelayCommand(
            ExecuteClearSearch,
            CanClearSearch);
        BrowseCommand = new RelayCommand(
            ExecuteBrowse,
            CanBrowse);
        LoadCommand = new RelayCommand(
            ExecuteLoad,
            CanLoad);
        AddCommand = new RelayCommand(
            ExecuteAdd,
            CanAdd);
        EditCommand = new RelayCommand(
            ExecuteEdit,
            CanEdit);
        SaveCommand = new RelayCommand(
            ExecuteSave,
            CanSave);
        CancelCommand = new RelayCommand(
            ExecuteCancel,
            CanCancel);
        DeleteCommand = new RelayCommand(
            ExecuteDelete,
            CanDelete);
        ConfirmDeleteCommand = new RelayCommand(
            ExecuteConfirmDelete,
            CanConfirmDelete);
        CancelDeleteCommand = new RelayCommand(
            ExecuteCancelDelete,
            CanCancelDelete);

        _commands.AddRange([
            ClearSearchCommand,
            BrowseCommand,
            LoadCommand,
            AddCommand,
            EditCommand,
            SaveCommand,
            CancelCommand,
            DeleteCommand,
            ConfirmDeleteCommand,
            CancelDeleteCommand,
        ]);
    }

    #region 属性
    private readonly List<RelayCommand> _commands = [];
    private IoConfigService? _service;
    private string _configFilePath;
    private string _selectedDirection = "输入IO";
    private string _searchText = string.Empty;
    private string _savedText = string.Empty;
    private bool _loadedInput;
    private IoPointConfiguration? _selectedPoint;
    private IoPointConfiguration? _draft;
    private bool _creating;
    private bool _deletePending;
    private string _statusMessage = "请选择配置文件，加载输入或输出 IO 文件。";
    public IReadOnlyList<string> Directions { get; } = ["输入IO", "输出IO"];
    public ObservableCollection<IoPointConfiguration> Points { get; } = [];
    public ICollectionView PointsView { get; }
    public string SearchText
    {
        get => _searchText;
        set { if (CanNavigate && SetProperty(ref _searchText, value)) RefreshSearch(); }
    }
    public string SearchSummary => $"{(PointsView.IsEmpty && !string.IsNullOrWhiteSpace(SearchText) ? "无匹配点位 · " : string.Empty)}显示 {PointsView.Cast<object>().Count()} / {Points.Count} 个点位";
    public string ConfigFilePath { get => _configFilePath; set { if (CanNavigate && SetProperty(ref _configFilePath, value)) RefreshCommands(); } }
    public string SelectedDirection
    {
        get => _selectedDirection;
        set
        {
            if (!CanNavigate || !Directions.Contains(value)) return;
            if (SetProperty(ref _selectedDirection, value))
            {
                // 切换方向时仍定位同目录的标准文件，不根据点位前缀猜测方向。
                ClearLoaded();
                try
                {
                    ConfigFilePath = Path.Combine(Path.GetDirectoryName(ConfigFilePath) ?? ToolConfigPaths.MachineDirectory,
                        value == "输入IO" ? "InputConfig.json" : "OutputConfig.json");
                    LoadExisting();
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
                {
                    StatusMessage = "操作失败：" + exception.Message;
                }
            }
        }
    }
    public IoPointConfiguration? SelectedPoint
    {
        get => _selectedPoint;
        set { if (CanNavigate && (value is null || PointsView.Contains(value)) && SetProperty(ref _selectedPoint, value)) RefreshCommands(); }
    }
    public IoPointConfiguration? Draft { get => _draft; private set => SetProperty(ref _draft, value); }
    public bool IsEditing => Draft is not null;
    public bool IsDeletePending => _deletePending;
    public bool CanNavigate => !IsEditing && !IsDeletePending;
    public string LoadedPath => _service is null ? "尚未加载文件" : _loadedInput ? _service.InputConfigPath : _service.OutputConfigPath;
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    #endregion

    #region 命令
    public RelayCommand ClearSearchCommand { get; }
    public RelayCommand BrowseCommand { get; }
    public RelayCommand LoadCommand { get; }
    public RelayCommand AddCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand ConfirmDeleteCommand { get; }
    public RelayCommand CancelDeleteCommand { get; }
    #endregion

    #region 方法
    /// <summary>首次进入且允许导航时加载已有 IO 点位配置；文件不存在时提示用户选择或创建。</summary>
    public void LoadExisting()
    {
        if (_service is not null || !CanNavigate || string.IsNullOrWhiteSpace(ConfigFilePath)) return;
        var file = ConfigFilePath;
        if (File.Exists(file)) LoadCommand.Execute(null);
        else StatusMessage = "当前文件不存在；点击加载可创建默认配置，或选择其他配置文件。";
    }

    // RelayCommand.Execute 不会自动检查可用条件，直接调用命令时也要保持原有的状态限制。
    /// <summary>允许导航时清空筛选条件，并统一报告操作错误。</summary>
    private void ExecuteClearSearch(object? parameter)
    {
        if (!CanClearSearch(parameter)) return;
        Run(ClearSearch);
    }

    /// <summary>判断当前可导航且存在需要清空的筛选文本。</summary>
    private bool CanClearSearch(object? parameter) => CanNavigate && !string.IsNullOrEmpty(SearchText);

    /// <summary>确认当前允许选择文件后打开文件选择入口。</summary>
    private void ExecuteBrowse(object? parameter)
    {
        if (!CanBrowse(parameter)) return;
        Run(Browse);
    }

    /// <summary>判断当前是否允许切换配置文件。</summary>
    private bool CanBrowse(object? parameter) => CanNavigate;

    /// <summary>确认路径及页面状态允许后加载配置。</summary>
    private void ExecuteLoad(object? parameter)
    {
        if (!CanLoad(parameter)) return;
        Run(Load);
    }

    /// <summary>判断当前可导航且已填写配置文件路径。</summary>
    private bool CanLoad(object? parameter) => CanNavigate && !string.IsNullOrWhiteSpace(ConfigFilePath);

    /// <summary>确认已加载配置且可导航后创建新增草稿。</summary>
    private void ExecuteAdd(object? parameter)
    {
        if (!CanAdd(parameter)) return;
        Run(BeginAdd);
    }

    /// <summary>判断当前已加载配置且没有编辑或删除确认。</summary>
    private bool CanAdd(object? parameter) => CanNavigate && _service is not null;

    /// <summary>确认当前允许修改后创建所选项的编辑草稿。</summary>
    private void ExecuteEdit(object? parameter)
    {
        if (!CanEdit(parameter)) return;
        Run(BeginEditSelected);
    }

    /// <summary>判断当前可导航且已选中可编辑项。</summary>
    private bool CanEdit(object? parameter) => CanNavigate && SelectedPoint is not null;

    /// <summary>仅在编辑期间执行校验和保存，并统一报告操作错误。</summary>
    private void ExecuteSave(object? parameter)
    {
        if (!CanSave(parameter)) return;
        Run(Save);
    }

    /// <summary>判断当前是否存在正在编辑的草稿。</summary>
    private bool CanSave(object? parameter) => IsEditing;

    /// <summary>仅在编辑期间放弃草稿并恢复浏览状态。</summary>
    private void ExecuteCancel(object? parameter)
    {
        if (!CanCancel(parameter)) return;
        Run(Cancel);
    }

    /// <summary>判断当前是否允许取消编辑。</summary>
    private bool CanCancel(object? parameter) => IsEditing;

    /// <summary>确认所选项可删除后进入删除确认状态。</summary>
    private void ExecuteDelete(object? parameter)
    {
        if (!CanDelete(parameter)) return;
        Run(RequestDelete);
    }

    /// <summary>判断当前可导航且存在可删除的所选项。</summary>
    private bool CanDelete(object? parameter) => CanNavigate && SelectedPoint is not null;

    /// <summary>仅在等待删除确认时执行删除并写入文件。</summary>
    private void ExecuteConfirmDelete(object? parameter)
    {
        if (!CanConfirmDelete(parameter)) return;
        Run(Delete);
    }

    /// <summary>判断当前是否正在等待删除确认。</summary>
    private bool CanConfirmDelete(object? parameter) => IsDeletePending;

    /// <summary>仅在等待删除确认时撤销删除请求。</summary>
    private void ExecuteCancelDelete(object? parameter)
    {
        if (!CanCancelDelete(parameter)) return;
        Run(CancelDelete);
    }

    /// <summary>判断当前是否存在可撤销的删除请求。</summary>
    private bool CanCancelDelete(object? parameter) => IsDeletePending;

    /// <summary>执行维护操作，将预期的文件或输入错误显示为状态消息。</summary>
    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            StatusMessage = "操作失败：" + exception.Message;
        }
    }

    /// <summary>清空筛选文本，触发列表视图和选中项更新。</summary>
    private void ClearSearch() => SearchText = string.Empty;
    /// <summary>创建新增项草稿，进入编辑状态。</summary>
    private void BeginAdd() => BeginEdit(true);
    /// <summary>复制当前所选项作为编辑草稿，保留列表中的已保存值。</summary>
    private void BeginEditSelected() => BeginEdit(false);

    /// <summary>冻结导航并提示确认删除当前IO 点位，此时尚未写入文件。</summary>
    private void RequestDelete()
    {
        _deletePending = true;
        NotifyMode();
        StatusMessage = "确认删除当前点位？确认后写入当前 IO 文件。";
    }

    /// <summary>退出删除确认状态，保留当前文件内容。</summary>
    private void CancelDelete()
    {
        _deletePending = false;
        NotifyMode();
        StatusMessage = "已取消删除。";
    }

    /// <summary>选择已有IO 点位配置文件，确认后立即加载所选文件。</summary>
    private void Browse()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择 IO 配置文件", Filter = "IO 配置文件 (*.json)|*.json", CheckFileExists = true,
            FileName = Path.GetFileName(ConfigFilePath), InitialDirectory = Path.GetDirectoryName(ConfigFilePath)
        };
        if (dialog.ShowDialog() == true) { ConfigFilePath = dialog.FileName; Load(); }
    }

    /// <summary>按标准文件名或所选方向加载 IO 配置，并记录文件内容以检测后续外部修改。</summary>
    private void Load()
    {
        ClearLoaded();
        var service = new IoConfigService(null, ConfigFilePath, ConfigFilePath);
        // 标准文件名自动匹配方向；自定义文件名沿用页面明确选择的方向。
        var fileName = Path.GetFileName(ConfigFilePath);
        if (string.Equals(fileName, "InputConfig.json", StringComparison.OrdinalIgnoreCase))
            SetProperty(ref _selectedDirection, "输入IO", nameof(SelectedDirection));
        else if (string.Equals(fileName, "OutputConfig.json", StringComparison.OrdinalIgnoreCase))
            SetProperty(ref _selectedDirection, "输出IO", nameof(SelectedDirection));
        var input = SelectedDirection == "输入IO";
        var path = input ? service.InputConfigPath : service.OutputConfigPath;
        var before = File.Exists(path) ? File.ReadAllText(path) : null;
        var points = input ? service.LoadInputs() : service.LoadOutputs();
        // 兼容原始导入数据的空名称，允许加载后人工补充；新增/编辑保存仍沿用名称必填校验。
        if (points.Any(p => p is null || string.IsNullOrWhiteSpace(p.Id)))
            throw new IOException("所选文件不是有效的 IO 配置，点位编号不能为空。");
        var after = File.ReadAllText(path);
        if (before is not null && before != after) throw new IOException("读取期间文件发生变化，请重新加载。");
        _service = service; _loadedInput = input; _savedText = after;
        foreach (var point in points) Points.Add(point);
        RefreshSearch();
        OnPropertyChanged(nameof(LoadedPath)); RefreshCommands();
        StatusMessage = $"已加载 {Path.GetFileName(path)}，共 {Points.Count} 个点位。";
    }

    /// <summary>清除已加载的IO 点位、当前选择及文件服务，更新列表和命令状态。</summary>
    private void ClearLoaded()
    {
        _service = null; _selectedPoint = null; Points.Clear();
        OnPropertyChanged(nameof(SelectedPoint)); OnPropertyChanged(nameof(LoadedPath)); OnPropertyChanged(nameof(SearchSummary)); RefreshCommands();
    }

    /// <summary>按IO 点位标识、名称及相关描述字段执行忽略大小写的包含筛选。</summary>
    private bool MatchesSearch(object item)
    {
        var query = SearchText.Trim();
        if (query.Length == 0) return true;
        var point = (IoPointConfiguration)item;
        return new[] { point.Id, point.Name, point.Description, point.Group, point.Tube, point.ControllerId }
            .Any(value => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);
    }

    /// <summary>刷新IO 点位筛选视图，将选择调整到可见项并更新结果摘要。</summary>
    private void RefreshSearch()
    {
        PointsView.Refresh();
        // 被筛除的点位不能继续作为修改或删除目标。
        if (SelectedPoint is null || !PointsView.Contains(SelectedPoint))
            SelectedPoint = PointsView.Cast<IoPointConfiguration>().FirstOrDefault();
        OnPropertyChanged(nameof(SearchSummary));
        RefreshCommands();
    }

    /// <summary>创建或复制IO 点位草稿，进入编辑状态而不修改已保存列表。</summary>
    private void BeginEdit(bool creating)
    {
        _creating = creating;
        Draft = creating ? new IoPointConfiguration() : Clone(SelectedPoint!);
        NotifyMode(); StatusMessage = "填写点位字段后保存，取消则丢弃草稿。";
    }

    /// <summary>校验点位必填字段和编号、名称唯一性，保存完整候选列表后退出编辑并回读配置。</summary>
    private void Save()
    {
        var draft = Clone(Draft!);
        draft.Id = draft.Id?.Trim() ?? string.Empty; draft.Name = draft.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(draft.Id) || string.IsNullOrWhiteSpace(draft.Name)) throw new ArgumentException("编号和名称不能为空。");
        var others = Points.Where(p => _creating || !ReferenceEquals(p, SelectedPoint));
        if (others.Any(p => string.Equals(p.Id, draft.Id, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Name, draft.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("同一文件中的编号和名称不能重复。");
        var candidate = Points.Select(Clone).ToList();
        if (_creating) candidate.Add(draft); else candidate[Points.IndexOf(SelectedPoint!)] = draft;
        Persist(candidate);
        Draft = null; NotifyMode(); ConfigFilePath = LoadedPath; Load(); StatusMessage = "IO 配置已保存。";
    }

    /// <summary>从完整列表移除所选IO 点位并保存，成功后退出确认状态并回读配置。</summary>
    private void Delete()
    {
        Persist(Points.Where(p => !ReferenceEquals(p, SelectedPoint)).Select(Clone).ToList());
        _deletePending = false; NotifyMode(); ConfigFilePath = LoadedPath; Load(); StatusMessage = "点位已删除。";
    }

    /// <summary>确认已加载文件未被外部修改后按加载方向保存完整点位列表，冲突时保留编辑状态。</summary>
    private void Persist(List<IoPointConfiguration> points)
    {
        // 保存只写已加载的文件；外部修改后拒绝覆盖，编辑内容保留供核对。
        if (File.ReadAllText(LoadedPath) != _savedText) throw new IOException("文件已被其他程序修改，请取消编辑并重新加载。");
        if (_loadedInput) _service!.SaveInputs(points); else _service!.SaveOutputs(points);
    }

    /// <summary>丢弃IO 点位编辑草稿并恢复浏览状态，不写入配置文件。</summary>
    private void Cancel() { Draft = null; NotifyMode(); StatusMessage = "已取消编辑，文件未修改。"; }
    /// <summary>通知编辑、删除确认和导航状态变化，并更新命令可用性。</summary>
    private void NotifyMode()
    {
        OnPropertyChanged(nameof(IsEditing)); OnPropertyChanged(nameof(IsDeletePending)); OnPropertyChanged(nameof(CanNavigate)); RefreshCommands();
    }
    /// <summary>通知所有维护命令重新计算可执行状态。</summary>
    private void RefreshCommands() { foreach (var command in _commands) command.RaiseCanExecuteChanged(); }
    /// <summary>复制IO 点位配置字段，隔离编辑草稿与列表中的已保存对象。</summary>
    private static IoPointConfiguration Clone(IoPointConfiguration p) => new()
    { ControllerId = p.ControllerId, Id = p.Id, Name = p.Name, Description = p.Description, Group = p.Group, Tube = p.Tube, Reverse = p.Reverse, IsEnabled = p.IsEnabled };
    #endregion
}
