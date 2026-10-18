using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Mvvm;
using Microsoft.Win32;
using System.Globalization;
using Tool.Services;

namespace Tool.ViewModels;

/// <summary>轴配置文件维护；列表仅显示已保存值，编辑草稿不会提前写入配置。</summary>
public sealed class AxisConfigViewModel : ObservableObject
{
    public AxisConfigViewModel(string? machineDirectory = null)
    {
        _configFilePath = Path.Combine(machineDirectory ?? ToolConfigPaths.MachineDirectory, "AxisConfig.json");
        // 仅过滤显示视图，保存和删除仍使用完整 Axes 集合，避免遗漏未匹配的轴。
        AxesView = new ListCollectionView(Axes) { Filter = MatchesSearch };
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
    private AxisConfigService? _service;
    private string _configFilePath;
    private string _axisNumberText = string.Empty;
    private string _searchText = string.Empty;
    private string _savedText = string.Empty;
    private AxisConfiguration? _selectedAxis;
    private AxisConfiguration? _draft;
    private bool _creating;
    private bool _deletePending;
    private string _statusMessage = "请选择配置文件，加载轴配置文件。";
    public ObservableCollection<AxisConfiguration> Axes { get; } = [];
    public ICollectionView AxesView { get; }
    public string AxisNumberText { get => _axisNumberText; set { if (IsEditing) SetProperty(ref _axisNumberText, value); } }
    public string SearchText
    {
        get => _searchText;
        set { if (CanNavigate && SetProperty(ref _searchText, value)) RefreshSearch(); }
    }
    public string SearchSummary => $"{(AxesView.IsEmpty && !string.IsNullOrWhiteSpace(SearchText) ? "无匹配轴 · " : string.Empty)}显示 {AxesView.Cast<object>().Count()} / {Axes.Count} 个轴";
    public string ConfigFilePath { get => _configFilePath; set { if (CanNavigate && SetProperty(ref _configFilePath, value)) RefreshCommands(); } }
    public AxisConfiguration? SelectedAxis
    {
        get => _selectedAxis;
        set { if (CanNavigate && (value is null || AxesView.Contains(value)) && SetProperty(ref _selectedAxis, value)) RefreshCommands(); }
    }
    public AxisConfiguration? Draft { get => _draft; private set => SetProperty(ref _draft, value); }
    public bool IsEditing => Draft is not null;
    public bool IsDeletePending => _deletePending;
    public bool CanNavigate => !IsEditing && !IsDeletePending;
    public string LoadedPath => _service?.ConfigPath ?? "尚未加载文件";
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
    public void LoadExisting()
    {
        if (_service is not null || !CanNavigate || string.IsNullOrWhiteSpace(ConfigFilePath)) return;
        var file = ConfigFilePath;
        if (File.Exists(file)) LoadCommand.Execute(null);
        else StatusMessage = "当前文件不存在；点击加载可创建默认配置，或选择其他配置文件。";
    }

    // RelayCommand.Execute 不会自动检查可用条件，直接调用命令时也要保持原有的状态限制。
    private void ExecuteClearSearch(object? parameter)
    {
        if (!CanClearSearch(parameter)) return;
        Run(ClearSearch);
    }

    private bool CanClearSearch(object? parameter) => CanNavigate && !string.IsNullOrEmpty(SearchText);

    private void ExecuteBrowse(object? parameter)
    {
        if (!CanBrowse(parameter)) return;
        Run(Browse);
    }

    private bool CanBrowse(object? parameter) => CanNavigate;

    private void ExecuteLoad(object? parameter)
    {
        if (!CanLoad(parameter)) return;
        Run(Load);
    }

    private bool CanLoad(object? parameter) => CanNavigate && !string.IsNullOrWhiteSpace(ConfigFilePath);

    private void ExecuteAdd(object? parameter)
    {
        if (!CanAdd(parameter)) return;
        Run(BeginAdd);
    }

    private bool CanAdd(object? parameter) => CanNavigate && _service is not null;

    private void ExecuteEdit(object? parameter)
    {
        if (!CanEdit(parameter)) return;
        Run(BeginEditSelected);
    }

    private bool CanEdit(object? parameter) => CanNavigate && SelectedAxis is not null;

    private void ExecuteSave(object? parameter)
    {
        if (!CanSave(parameter)) return;
        Run(Save);
    }

    private bool CanSave(object? parameter) => IsEditing;

    private void ExecuteCancel(object? parameter)
    {
        if (!CanCancel(parameter)) return;
        Run(Cancel);
    }

    private bool CanCancel(object? parameter) => IsEditing;

    private void ExecuteDelete(object? parameter)
    {
        if (!CanDelete(parameter)) return;
        Run(RequestDelete);
    }

    private bool CanDelete(object? parameter) => CanNavigate && SelectedAxis is not null;

    private void ExecuteConfirmDelete(object? parameter)
    {
        if (!CanConfirmDelete(parameter)) return;
        Run(Delete);
    }

    private bool CanConfirmDelete(object? parameter) => IsDeletePending;

    private void ExecuteCancelDelete(object? parameter)
    {
        if (!CanCancelDelete(parameter)) return;
        Run(CancelDelete);
    }

    private bool CanCancelDelete(object? parameter) => IsDeletePending;

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { StatusMessage = "操作失败：" + exception.Message; }
    }

    private void ClearSearch() => SearchText = string.Empty;
    private void BeginAdd() => BeginEdit(true);
    private void BeginEditSelected() => BeginEdit(false);

    private void RequestDelete()
    {
        _deletePending = true;
        NotifyMode();
        StatusMessage = "确认删除当前轴？确认后写入当前轴配置文件。";
    }

    private void CancelDelete()
    {
        _deletePending = false;
        NotifyMode();
        StatusMessage = "已取消删除。";
    }

    private void Browse()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择轴配置文件", Filter = "轴配置文件 (*.json)|*.json", CheckFileExists = true,
            FileName = Path.GetFileName(ConfigFilePath), InitialDirectory = Path.GetDirectoryName(ConfigFilePath)
        };
        if (dialog.ShowDialog() == true) { ConfigFilePath = dialog.FileName; Load(); }
    }

    private void Load()
    {
        ClearLoaded();
        var service = new AxisConfigService(null, ConfigFilePath);
        var path = service.ConfigPath;
        var before = File.Exists(path) ? File.ReadAllText(path) : null;
        var axes = service.Load();
        if (axes.Any(axis => axis is null || string.IsNullOrWhiteSpace(axis.AxisName) || string.IsNullOrWhiteSpace(axis.Type)))
            throw new IOException("所选文件不是有效的轴配置，轴名称和类型不能为空。");
        var after = File.ReadAllText(path);
        if (before is not null && before != after) throw new IOException("读取期间文件发生变化，请重新加载。");
        _service = service; _savedText = after;
        foreach (var axis in axes) Axes.Add(axis);
        RefreshSearch();
        OnPropertyChanged(nameof(LoadedPath)); RefreshCommands();
        StatusMessage = $"已加载 {Path.GetFileName(path)}，共 {Axes.Count} 个轴。";
    }

    private void ClearLoaded()
    {
        _service = null; _selectedAxis = null; Axes.Clear();
        OnPropertyChanged(nameof(SelectedAxis)); OnPropertyChanged(nameof(LoadedPath)); OnPropertyChanged(nameof(SearchSummary)); RefreshCommands();
    }

    private bool MatchesSearch(object item)
    {
        var query = SearchText.Trim();
        if (query.Length == 0) return true;
        var point = (AxisConfiguration)item;
        return new[] { point.AxisNo.ToString(CultureInfo.InvariantCulture), point.AxisName, point.Description, point.Group, point.Type, point.ControllerId }
            .Any(value => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);
    }

    private void RefreshSearch()
    {
        AxesView.Refresh();
        // 被筛除的轴不能继续作为修改或删除目标。
        if (SelectedAxis is null || !AxesView.Contains(SelectedAxis))
            SelectedAxis = AxesView.Cast<AxisConfiguration>().FirstOrDefault();
        OnPropertyChanged(nameof(SearchSummary));
        RefreshCommands();
    }

    private void BeginEdit(bool creating)
    {
        _creating = creating;
        Draft = creating ? new AxisConfiguration() : Clone(SelectedAxis!);
        AxisNumberText = Draft.AxisNo.ToString(CultureInfo.InvariantCulture);
        NotifyMode(); StatusMessage = "填写轴字段后保存，取消则丢弃草稿。";
    }

    private void Save()
    {
        var draft = Clone(Draft!);
        // 编号独立保留输入文本，解析失败不能用草稿中的旧整数静默保存。
        if (!int.TryParse(AxisNumberText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var axisNo) || axisNo < 0)
            throw new ArgumentException("轴编号必须为非负整数。");
        draft.AxisNo = axisNo;
        draft.AxisName = draft.AxisName?.Trim() ?? string.Empty;
        draft.Type = draft.Type?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(draft.AxisName) || string.IsNullOrWhiteSpace(draft.Type))
            throw new ArgumentException("轴名称和轴类型不能为空。");
        var others = Axes.Where(axis => _creating || !ReferenceEquals(axis, SelectedAxis));
        if (others.Any(axis => axis.AxisNo == draft.AxisNo || string.Equals(axis.AxisName, draft.AxisName, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("同一文件中的轴编号和名称不能重复。");
        var candidate = Axes.Select(Clone).ToList();
        if (_creating) candidate.Add(draft); else candidate[Axes.IndexOf(SelectedAxis!)] = draft;
        Persist(candidate);
        Draft = null; NotifyMode(); ConfigFilePath = LoadedPath; Load(); StatusMessage = "轴配置已保存。";
    }

    private void Delete()
    {
        Persist(Axes.Where(p => !ReferenceEquals(p, SelectedAxis)).Select(Clone).ToList());
        _deletePending = false; NotifyMode(); ConfigFilePath = LoadedPath; Load(); StatusMessage = "轴已删除。";
    }

    private void Persist(List<AxisConfiguration> axes)
    {
        // 保存只写已加载的文件；外部修改后拒绝覆盖，编辑内容保留供核对。
        if (File.ReadAllText(LoadedPath) != _savedText) throw new IOException("文件已被其他程序修改，请取消编辑并重新加载。");
        _service!.Save(axes);
    }

    private void Cancel() { Draft = null; NotifyMode(); StatusMessage = "已取消编辑，文件未修改。"; }
    private void NotifyMode()
    {
        OnPropertyChanged(nameof(IsEditing)); OnPropertyChanged(nameof(IsDeletePending)); OnPropertyChanged(nameof(CanNavigate)); RefreshCommands();
    }
    private void RefreshCommands() { foreach (var command in _commands) command.RaiseCanExecuteChanged(); }
    private static AxisConfiguration Clone(AxisConfiguration p) => new()
    { ControllerId = p.ControllerId, AxisNo = p.AxisNo, AxisName = p.AxisName, Description = p.Description, Group = p.Group, Type = p.Type };
    #endregion
}
