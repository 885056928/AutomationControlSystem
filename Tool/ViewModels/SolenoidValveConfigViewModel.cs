using System.Globalization;
using System.IO;
using System.Text.Json;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Mvvm;
using Microsoft.Win32;
using Tool.Services;

namespace Tool.ViewModels;

/// <summary>维护 Main 使用的电磁阀文件，只有保存和确认删除会写入已加载配置。</summary>
public sealed class SolenoidValveConfigViewModel : ObservableObject
{
    public SolenoidValveConfigViewModel(string? machineDirectory = null)
    {
        _configFilePath = new SolenoidValveConfigService(machineDirectory ?? ToolConfigPaths.MachineDirectory).ConfigPath;
        BrowseCommand = new RelayCommand(ExecuteBrowse, CanNavigateWithParameter);
        LoadCommand = new RelayCommand(ExecuteLoad, CanLoad);
        AddCommand = new RelayCommand(ExecuteAdd, CanAdd);
        EditCommand = new RelayCommand(ExecuteEdit, CanEdit);
        SaveCommand = new RelayCommand(ExecuteSave, CanSave);
        CancelCommand = new RelayCommand(ExecuteCancel, CanSave);
        DeleteCommand = new RelayCommand(ExecuteDelete, CanEdit);
        ConfirmDeleteCommand = new RelayCommand(ExecuteConfirmDelete, CanConfirmDelete);
        CancelDeleteCommand = new RelayCommand(ExecuteCancelDelete, CanConfirmDelete);
        _commands = [BrowseCommand, LoadCommand, AddCommand, EditCommand, SaveCommand, CancelCommand,
            DeleteCommand, ConfirmDeleteCommand, CancelDeleteCommand];
    }

    #region 属性

    private readonly RelayCommand[] _commands;
    private SolenoidValveConfigService? _service;
    private string _configFilePath;
    private string _savedText = string.Empty;
    private string _statusMessage = "请选择电磁阀配置文件。";
    private IReadOnlyList<SolenoidValveConfiguration> _valves = [];
    private SolenoidValveConfiguration? _selectedValve;
    private SolenoidValveConfiguration? _editingValve;
    private SolenoidValveDraft? _draft;
    private bool _isDeletePending;

    public string ConfigFilePath
    {
        get => _configFilePath;
        set
        {
            if (CanNavigate && SetProperty(ref _configFilePath, value)) RefreshCommands();
        }
    }

    public string LoadedPath => _service?.ConfigPath ?? "尚未加载文件";
    public IReadOnlyList<SolenoidValveConfiguration> Valves
    {
        get => _valves;
        private set => SetProperty(ref _valves, value);
    }

    public SolenoidValveConfiguration? SelectedValve
    {
        get => _selectedValve;
        set
        {
            if (CanNavigate && (value is null || Valves.Contains(value)) && SetProperty(ref _selectedValve, value)) RefreshCommands();
        }
    }

    public SolenoidValveDraft? Draft
    {
        get => _draft;
        private set => SetProperty(ref _draft, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public IReadOnlyList<string> InputIds { get; private set; } = [];
    public IReadOnlyList<string> OutputIds { get; private set; } = [];
    public bool IsEditing => Draft is not null;
    public bool IsDeletePending => _isDeletePending;
    public bool CanNavigate => !IsEditing && !IsDeletePending;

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

    /// <summary>首次进入只读取已有文件，创建默认空文件要由用户点击加载。</summary>
    public void LoadExisting()
    {
        if (_service is not null || !CanLoad(null)) return;
        if (File.Exists(ConfigFilePath)) ExecuteLoad(null);
        else StatusMessage = "当前文件不存在。点击加载创建空配置，或选择已有电磁阀配置文件。";
    }

    private bool CanNavigateWithParameter(object? parameter) => CanNavigate;
    private bool CanLoad(object? parameter) => CanNavigate && !string.IsNullOrWhiteSpace(ConfigFilePath);
    private bool CanAdd(object? parameter) => CanNavigate && _service is not null;
    private bool CanEdit(object? parameter) => CanAdd(parameter) && SelectedValve is not null;
    private bool CanSave(object? parameter) => IsEditing;
    private bool CanConfirmDelete(object? parameter) => IsDeletePending;

    private void ExecuteBrowse(object? parameter)
    {
        if (CanNavigate) Run(Browse);
    }

    private void ExecuteLoad(object? parameter)
    {
        if (CanLoad(parameter)) Run(Load);
    }

    private void ExecuteAdd(object? parameter)
    {
        if (CanAdd(parameter)) BeginEdit(null);
    }

    private void ExecuteEdit(object? parameter)
    {
        if (CanEdit(parameter)) BeginEdit(SelectedValve);
    }

    private void ExecuteSave(object? parameter)
    {
        if (CanSave(parameter)) Run(Save);
    }

    private void ExecuteCancel(object? parameter)
    {
        if (!CanSave(parameter)) return;
        EndEdit();
        StatusMessage = "已取消编辑，文件未修改。";
    }

    private void ExecuteDelete(object? parameter)
    {
        if (!CanEdit(parameter)) return;
        _isDeletePending = true;
        NotifyMode();
    }

    private void ExecuteConfirmDelete(object? parameter)
    {
        if (CanConfirmDelete(parameter)) Run(Delete);
    }

    private void ExecuteCancelDelete(object? parameter)
    {
        if (!CanConfirmDelete(parameter)) return;
        _isDeletePending = false;
        NotifyMode();
        StatusMessage = "已取消删除。";
    }

    /// <summary>选择文件后立即读取，后续保存仍使用成功加载的绝对路径。</summary>
    private void Browse()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择电磁阀配置文件",
            Filter = "电磁阀配置文件 (SolenoidValveConfig.json)|SolenoidValveConfig.json|JSON 文件 (*.json)|*.json",
            CheckFileExists = true,
            FileName = Path.GetFileName(ConfigFilePath),
            InitialDirectory = Path.GetDirectoryName(ConfigFilePath)
        };
        if (dialog.ShowDialog() != true) return;
        ConfigFilePath = dialog.FileName;
        Load();
    }

    private void Load()
    {
        _service = null;
        SetList([], null);
        SetIoChoices([], []);
        OnPropertyChanged(nameof(LoadedPath));

        var service = new SolenoidValveConfigService(null, ConfigFilePath);
        var path = service.ConfigPath;
        var text = File.Exists(path) ? File.ReadAllText(path) : null;
        ValidateDocument(path, text);
        var valves = service.Load();
        var savedText = File.ReadAllText(path);
        if (text is not null && !string.Equals(text, savedText, StringComparison.Ordinal))
            throw new IOException("读取期间文件发生变化，请重新加载。");

        _service = service;
        _savedText = savedText;
        SetList(valves, valves.FirstOrDefault());
        OnPropertyChanged(nameof(LoadedPath));
        StatusMessage = $"已加载 {Path.GetFileName(path)}，共 {Valves.Count} 个电磁阀。";
        Run(LoadIoChoices);
    }

    /// <summary>通用 JSON 反序列化会忽略未知字段，先拒绝误选的 IO 或其他配置以免覆盖其内容。</summary>
    private static void ValidateDocument(string path, string? text)
    {
        string[] reserved = ["InputConfig.json", "OutputConfig.json", "AxisConfig.json", "SystemConfig.json", "AppMenuConfig.json"];
        var fileName = Path.GetFileName(path);
        if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase) || reserved.Contains(fileName, StringComparer.OrdinalIgnoreCase))
            throw new IOException("请选择电磁阀 JSON 配置文件。");
        if (text is null) return;

        using var document = JsonDocument.Parse(text);
        var isValveFile = string.Equals(fileName, "SolenoidValveConfig.json", StringComparison.OrdinalIgnoreCase);
        if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.EnumerateArray().Any(item => !IsValveEntry(item, isValveFile)))
            throw new IOException("所选文件不是有效的电磁阀配置。请检查阀点位字段。");
    }

    private static bool IsValveEntry(JsonElement item, bool isValveFile)
    {
        if (item.ValueKind != JsonValueKind.Object) return false;
        string[] valveFields = ["OutputId", "ExtendedInputId", "RetractedInputId", "ExtendOn", "TimeoutMs"];
        if (item.EnumerateObject().Any(field => valveFields.Contains(field.Name, StringComparer.OrdinalIgnoreCase))) return true;

        // 正式阀文件中允许先手写编号、名称和启用状态，之后再用 Tool 补齐点位。
        string[] basicFields = ["ID", "Name", "IsEnable"];
        return isValveFile && item.EnumerateObject().Any() && item.EnumerateObject()
            .All(field => basicFields.Contains(field.Name, StringComparer.OrdinalIgnoreCase));
    }

    private void LoadIoChoices()
    {
        var io = new IoConfigService(Path.GetDirectoryName(LoadedPath));
        var inputs = File.Exists(io.InputConfigPath) ? GetIoIds(io.LoadExistingInputs()) : [];
        var outputs = File.Exists(io.OutputConfigPath) ? GetIoIds(io.LoadExistingOutputs()) : [];
        SetIoChoices(inputs, outputs);
    }

    private static string[] GetIoIds(IReadOnlyList<IoPointConfiguration> points) => points
        .Select(point => point?.Id?.Trim()).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
        .Where(id => SolenoidValveConfigService.FindEnabledPoint(points, id) is not null).ToArray();

    private void SetIoChoices(IReadOnlyList<string> inputs, IReadOnlyList<string> outputs)
    {
        InputIds = inputs;
        OutputIds = outputs;
        OnPropertyChanged(nameof(InputIds));
        OnPropertyChanged(nameof(OutputIds));
    }

    private void BeginEdit(SolenoidValveConfiguration? valve)
    {
        _editingValve = valve;
        Draft = new SolenoidValveDraft(valve ?? new SolenoidValveConfiguration());
        NotifyMode();
    }

    private void EndEdit()
    {
        _editingValve = null;
        Draft = null;
        NotifyMode();
    }

    private void Save()
    {
        var draft = Draft!;
        if (!int.TryParse(draft.TimeoutText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var timeout) || timeout <= 0)
            throw new ArgumentException("到位超时必须为大于 0 的整数，单位为毫秒。");

        var valve = new SolenoidValveConfiguration
        {
            Id = draft.Id.Trim(), Name = draft.Name.Trim(), OutputId = draft.OutputId.Trim(),
            ExtendedInputId = draft.ExtendedInputId.Trim(), RetractedInputId = draft.RetractedInputId.Trim(),
            ExtendOn = draft.ExtendOn, TimeoutMs = timeout, IsEnabled = draft.IsEnabled
        };
        ValidateValve(valve);
        var candidate = Valves.Select(item => ReferenceEquals(item, _editingValve) ? valve : item).ToList();
        if (_editingValve is null) candidate.Add(valve);
        Persist(candidate);
        EndEdit();
        SetList(candidate, valve);
        StatusMessage = "电磁阀配置已保存。";
    }

    /// <summary>禁用项可以保存接线草稿，启用时按与 Main 一致的规则核对同目录 IO 文件。</summary>
    private void ValidateValve(SolenoidValveConfiguration valve)
    {
        var others = Valves.Where(item => !ReferenceEquals(item, _editingValve));
        if (valve.Id.Length == 0 || valve.Name.Length == 0) throw new ArgumentException("电磁阀编号和名称不能为空。");
        if (others.Any(item => SameId(item.Id, valve.Id))) throw new ArgumentException("电磁阀编号重复。");
        if (!valve.IsEnabled) return;
        if (!valve.ExtendOn.HasValue) throw new ArgumentException("启用前请选择伸出时的逻辑输出（ON 或 OFF）。");
        if (others.Any(item => item.IsEnabled && SameId(item.OutputId, valve.OutputId)))
            throw new ArgumentException("已启用的电磁阀不能使用同一个输出点位。");

        var io = new IoConfigService(Path.GetDirectoryName(LoadedPath));
        var inputs = io.LoadExistingInputs();
        var outputs = io.LoadExistingOutputs();
        if (SolenoidValveConfigService.FindEnabledPoint(outputs, valve.OutputId) is null)
            throw new ArgumentException("请选择 OutputConfig.json 中唯一、启用且设置了控制器的输出点位。");
        if (SameId(valve.ExtendedInputId, valve.RetractedInputId) ||
            SolenoidValveConfigService.FindEnabledPoint(inputs, valve.ExtendedInputId) is null ||
            SolenoidValveConfigService.FindEnabledPoint(inputs, valve.RetractedInputId) is null)
            throw new ArgumentException("请选择 InputConfig.json 中两个不同、启用且设置了控制器的到位输入点位。");
    }

    private static bool SameId(string? left, string? right) => string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);

    private void Delete()
    {
        var candidate = Valves.Where(item => !ReferenceEquals(item, SelectedValve)).ToList();
        Persist(candidate);
        _isDeletePending = false;
        NotifyMode();
        SetList(candidate, candidate.FirstOrDefault());
        StatusMessage = "已删除电磁阀。";
    }

    private void Persist(List<SolenoidValveConfiguration> candidate)
    {
        // 磁盘已有外部变更时保留草稿并拒绝覆盖。
        if (!string.Equals(File.ReadAllText(LoadedPath), _savedText, StringComparison.Ordinal))
            throw new IOException("文件已被其他程序修改，请取消当前操作并重新加载。");
        _service!.Save(candidate);
        _savedText = File.ReadAllText(LoadedPath);
    }

    private void SetList(IReadOnlyList<SolenoidValveConfiguration> valves, SolenoidValveConfiguration? selected)
    {
        Valves = valves;
        SelectedValve = selected;
        RefreshCommands();
    }

    private void NotifyMode()
    {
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
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException or NotSupportedException)
        {
            StatusMessage = "操作失败：" + error.Message;
        }
    }

    #endregion
}
