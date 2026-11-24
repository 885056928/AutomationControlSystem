using System.ComponentModel;
using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Mvvm;
using Microsoft.Win32;

namespace BasicConfig.ViewModels;

/// <summary>Main 和 Tool 共用的示教点编辑器，保存与轴运动相互独立。</summary>
public sealed class TeachPointConfigViewModel : ObservableObject
{
    public TeachPointConfigViewModel(bool canChooseFile = false, string? configPath = null)
    {
        CanChooseFile = canChooseFile;
        _filePath = new TeachPointConfigService(configPath).ConfigPath;
        BrowseCommand = new RelayCommand(Browse, CanBrowse);
        LoadCommand = new RelayCommand(Load, CanLoad);
        AddCommand = new RelayCommand(Add, CanAdd);
        EditCommand = new RelayCommand(Edit, CanEdit);
        SaveCommand = new RelayCommand(Save, CanSave);
        CancelCommand = new RelayCommand(Cancel, CanSave);
        DeleteCommand = new RelayCommand(RequestDelete, CanDelete);
        ConfirmDeleteCommand = new RelayCommand(ConfirmDelete, CanConfirmDelete);
        CancelDeleteCommand = new RelayCommand(CancelDelete, CanConfirmDelete);
        _commands = [BrowseCommand, LoadCommand, AddCommand, EditCommand, SaveCommand, CancelCommand,
            DeleteCommand, ConfirmDeleteCommand, CancelDeleteCommand];
    }

    #region 属性
    private readonly RelayCommand[] _commands;
    private string _filePath;
    private TeachPointConfigService? _service;
    private string _loadedText = string.Empty;
    private string _status = string.Empty;
    private IReadOnlyList<TeachPointConfiguration> _points = [];
    private IReadOnlyList<AxisConfiguration> _axes = [];
    private TeachPointConfiguration? _selectedPoint;
    private TeachPointConfiguration? _editingPoint;
    private TeachPointDraft? _draft;
    private bool _locked;
    private bool _deletePending;
    private bool _hasLoaded;

    public bool CanChooseFile { get; }
    public string DisplayPath => _filePath;
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public IReadOnlyList<TeachPointConfiguration> Points { get => _points; private set => SetProperty(ref _points, value); }
    public IReadOnlyList<AxisConfiguration> Axes { get => _axes; private set => SetProperty(ref _axes, value); }
    public TeachPointConfiguration? SelectedPoint
    {
        get => _selectedPoint;
        set
        {
            if (CanNavigate && (value is null || Points.Contains(value)) && SetProperty(ref _selectedPoint, value)) RefreshCommands();
        }
    }
    public TeachPointDraft? Draft => _draft;
    public AxisConfiguration? DraftAxis => Draft?.Axis;
    public bool IsEditing => _draft is not null;
    public bool IsDeletePending => _deletePending;
    public bool CanNavigate => !_locked && !IsEditing && !IsDeletePending;
    public bool IsLocked
    {
        get => _locked;
        set
        {
            if (SetProperty(ref _locked, value)) RefreshModes();
        }
    }
    #endregion

    #region 命令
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
    public void LoadOnEntry()
    {
        if (!CanLoad(null) || (CanChooseFile && _hasLoaded)) return;
        _hasLoaded = true;
        Run(LoadExisting);
    }

    private bool CanBrowse(object? parameter) => CanChooseFile && CanNavigate;
    private bool CanLoad(object? parameter) => CanNavigate;
    private bool CanAdd(object? parameter) => CanNavigate && _service is not null && Axes.Count > 0;
    private bool CanEdit(object? parameter) => CanAdd(parameter) && SelectedPoint is not null;
    private bool CanSave(object? parameter) => !IsLocked && IsEditing;
    private bool CanDelete(object? parameter) => CanNavigate && SelectedPoint is not null;
    private bool CanConfirmDelete(object? parameter) => !IsLocked && IsDeletePending;

    private void Browse(object? parameter)
    {
        if (!CanBrowse(parameter)) return;
        Run(SelectFile);
    }

    private void SelectFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择示教点配置文件",
            Filter = $"示教点配置|{TeachPointConfigService.FileName}",
            InitialDirectory = Path.GetDirectoryName(DisplayPath),
            FileName = TeachPointConfigService.FileName,
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        _filePath = dialog.FileName;
        LoadExisting();
    }

    private void Load(object? parameter)
    {
        if (CanLoad(parameter)) Run(CreateOrLoad);
    }

    private void CreateOrLoad()
    {
        new TeachPointConfigService(DisplayPath).EnsureCreated();
        LoadExisting();
    }

    private void LoadExisting()
    {
        var path = DisplayPath;
        var previousName = SelectedPoint?.Name;
        _service = null;
        Points = [];
        Axes = [];
        SelectedPoint = null;
        OnPropertyChanged(nameof(DisplayPath));
        RefreshCommands();
        if (!File.Exists(path))
        {
            Status = "配置文件尚未创建。点击加载可创建空配置，或选择其他程序目录中的现有文件。";
            return;
        }

        var service = new TeachPointConfigService(path);
        var text = File.ReadAllText(service.ConfigPath);
        var points = service.LoadExisting();
        if (text != File.ReadAllText(service.ConfigPath)) throw new IOException("读取期间文件发生变化，请重新加载。");
        _service = service;
        _loadedText = text;
        Points = points;
        SelectedPoint = points.FirstOrDefault(point => point.Name == previousName) ?? points.FirstOrDefault();
        Status = $"已加载 {points.Count} 个示教点。";
        Axes = service.LoadAxes();
        if (Axes.Count == 0) Status = "未找到已配置控制器的轴，请检查同目录的 AxisConfig.json。";
        RefreshCommands();
    }

    private void Add(object? parameter)
    {
        if (CanAdd(parameter)) BeginEdit(null);
    }

    private void Edit(object? parameter)
    {
        if (CanEdit(parameter)) BeginEdit(SelectedPoint);
    }

    private void BeginEdit(TeachPointConfiguration? point)
    {
        _editingPoint = point;
        var axis = point is null ? null : Axes.FirstOrDefault(item => TeachPointConfigService.MatchesAxis(point, item));
        _draft = new TeachPointDraft(point, axis);
        _draft.PropertyChanged += OnDraftChanged;
        RefreshModes();
    }

    private void OnDraftChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(TeachPointDraft.Axis)) OnPropertyChanged(nameof(DraftAxis));
    }

    private void EndEdit()
    {
        if (_draft is not null) _draft.PropertyChanged -= OnDraftChanged;
        _draft = null;
        _editingPoint = null;
        RefreshModes();
    }

    private void Save(object? parameter)
    {
        if (CanSave(parameter)) Run(SaveDraft);
    }

    private void SaveDraft()
    {
        var point = Draft!.Build();
        if (!_service!.LoadAxes().Any(axis => TeachPointConfigService.MatchesAxis(point, axis)))
            throw new IOException("所选轴的配置已变更，请重新加载后选择轴。");
        var points = Points.Select(item => ReferenceEquals(item, _editingPoint) ? point : item).ToList();
        if (_editingPoint is null) points.Add(point);
        Persist(points);
        EndEdit();
        SelectedPoint = point;
        Status = "示教点已保存。";
    }

    private void Cancel(object? parameter)
    {
        if (!CanSave(parameter)) return;
        EndEdit();
        Status = "已取消编辑。";
    }

    private void RequestDelete(object? parameter)
    {
        if (!CanDelete(parameter)) return;
        _deletePending = true;
        RefreshModes();
    }

    private void ConfirmDelete(object? parameter)
    {
        if (CanConfirmDelete(parameter)) Run(DeletePoint);
    }

    private void DeletePoint()
    {
        var points = Points.Where(item => !ReferenceEquals(item, SelectedPoint)).ToList();
        Persist(points);
        _deletePending = false;
        RefreshModes();
        SelectedPoint = points.FirstOrDefault();
        Status = "示教点已删除。";
    }

    private void CancelDelete(object? parameter)
    {
        if (!CanConfirmDelete(parameter)) return;
        _deletePending = false;
        RefreshModes();
    }

    private void Persist(List<TeachPointConfiguration> points)
    {
        _loadedText = _service!.Save(points, _loadedText);
        Points = points;
    }

    private void EnsureFileUnchanged()
    {
        if (_service is null || _loadedText != File.ReadAllText(_service.ConfigPath))
            throw new IOException("示教文件已变更，请重新加载。");
    }

    /// <summary>下发前复核已选的保存值与当前轴配置，避免使用 Tool 已覆盖的点位或轴映射。</summary>
    public void ValidateMotionPoint(TeachPointConfiguration point)
    {
        EnsureFileUnchanged();
        if (!ReferenceEquals(point, SelectedPoint) || !_service!.LoadAxes().Any(axis => TeachPointConfigService.MatchesAxis(point, axis)))
            throw new IOException("示教点或轴映射已变更，请重新加载。");
    }

    private void RefreshModes()
    {
        OnPropertyChanged(nameof(Draft));
        OnPropertyChanged(nameof(DraftAxis));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsDeletePending));
        OnPropertyChanged(nameof(CanNavigate));
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        foreach (var command in _commands) command.RaiseCanExecuteChanged();
    }

    private void Run(Action operation)
    {
        try
        {
            operation();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Status = "操作失败：" + error.Message;
        }
    }
    #endregion
}
