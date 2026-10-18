using System.Collections.ObjectModel;
using System.Data;
using System.IO;
using System.Windows.Input;
using Common.Mvvm;
using Common.Security;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;
using Tool.Models;
using Tool.Services;

namespace Tool.ViewModels;

public sealed class DatabaseViewModel : ObservableObject
{
    public DatabaseViewModel()
    {
        BrowseCommand = new RelayCommand(
            ExecuteBrowse,
            CanBrowse);
        OpenCommand = new RelayCommand(
            ExecuteOpen,
            CanOpen);
        RefreshCommand = new RelayCommand(
            ExecuteRefresh,
            CanRefresh);
        PreviousCommand = new RelayCommand(
            ExecutePrevious,
            CanPrevious);
        NextCommand = new RelayCommand(
            ExecuteNext,
            CanNext);
        NewCommand = new RelayCommand(
            ExecuteNew,
            CanNew);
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
            (RelayCommand)BrowseCommand,
            (RelayCommand)OpenCommand,
            (RelayCommand)RefreshCommand,
            (RelayCommand)PreviousCommand,
            (RelayCommand)NextCommand,
            (RelayCommand)NewCommand,
            (RelayCommand)EditCommand,
            (RelayCommand)SaveCommand,
            (RelayCommand)CancelCommand,
            (RelayCommand)DeleteCommand,
            (RelayCommand)ConfirmDeleteCommand,
            (RelayCommand)CancelDeleteCommand,
        ]);
    }

    #region 属性
    private SqliteDatabaseService? _service;
    private DatabaseTablePage? _page;
    private DataRow? _editingRow;
    private DataRow? _deleteRow;
    private string _databasePath = string.Empty;
    private string? _selectedTable;
    private DataRowView? _selectedRow;
    private string _statusMessage = "请选择已有 SQLite 数据库文件。";
    private string _newPassword = string.Empty;
    private bool _isEditing;
    private bool _isCreating;
    private bool _isDeletePending;
    private readonly List<RelayCommand> _commands = [];
    public string DatabasePath { get => _databasePath; set => SetProperty(ref _databasePath, value); }
    public string OpenedPath => _service?.DatabasePath ?? "未打开数据库";
    public ObservableCollection<string> Tables { get; } = [];
    public ObservableCollection<DatabaseFieldViewModel> Fields { get; } = [];
    public DataView? Rows => _page?.Rows.DefaultView;
    public bool HasTables => Tables.Count > 0;
    public string? SelectedTable
    {
        get => _selectedTable;
        set
        {
            if (!CanNavigate || value is not null && !Tables.Contains(value)) return;
            if (SetProperty(ref _selectedTable, value)) Run(() => LoadPage(0));
        }
    }
    public DataRowView? SelectedRow
    {
        get => _selectedRow;
        set { if (IsEditing || IsDeletePending) return; if (SetProperty(ref _selectedRow, value)) RefreshCommands(); }
    }
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    /// <summary>用户记录的新密码草稿，保存时转换为哈希；修改时留空保留原密码。</summary>
    public string NewPassword { get => _newPassword; set => SetProperty(ref _newPassword, value); }
    public bool CanSetPassword => _page?.TableName.Equals("Users", StringComparison.OrdinalIgnoreCase) == true
        && _page.Columns.Any(column => column.Name == "PasswordHash" && !column.IsGenerated)
        && _page.Columns.Any(column => column.Name == "PasswordSalt" && !column.IsGenerated);
    public bool IsEditing => _isEditing;
    public bool IsCreating => _isCreating;
    public bool IsDeletePending => _isDeletePending;
    public bool CanNavigate => !IsEditing && !IsDeletePending;
    public string EditorTitle => IsCreating ? "新增记录" : "修改记录";
    public string PageSummary => _page is null ? "未加载数据" : $"第 {_page.Offset / SqliteDatabaseService.PageSize + 1} 页 · {_page.Rows.Rows.Count} 条记录 · 每页 {SqliteDatabaseService.PageSize} 条";
    private bool CanMutate => _page?.CanEdit == true && SelectedRow is not null && CanNavigate;
    #endregion
    #region 命令
    public ICommand BrowseCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand PreviousCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand NewCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand ConfirmDeleteCommand { get; }
    public ICommand CancelDeleteCommand { get; }
    #endregion
    #region 方法
    // RelayCommand.Execute 不会自动检查可用条件，直接调用命令时也要保持原有的状态限制。
    private void ExecuteBrowse(object? parameter)
    {
        if (!CanBrowse(parameter)) return;
        Run(Browse);
    }

    private bool CanBrowse(object? parameter) => CanNavigate;

    private void ExecuteOpen(object? parameter)
    {
        if (!CanOpen(parameter)) return;
        Run(OpenDatabase);
    }

    private bool CanOpen(object? parameter) => CanNavigate;

    private void ExecuteRefresh(object? parameter)
    {
        if (!CanRefresh(parameter)) return;
        Run(RefreshTables);
    }

    private bool CanRefresh(object? parameter) => CanNavigate && _service is not null;

    private void ExecutePrevious(object? parameter)
    {
        if (!CanPrevious(parameter)) return;
        Run(LoadPreviousPage);
    }

    private bool CanPrevious(object? parameter) => CanNavigate && _page?.Offset > 0;

    private void ExecuteNext(object? parameter)
    {
        if (!CanNext(parameter)) return;
        Run(LoadNextPage);
    }

    private bool CanNext(object? parameter) => CanNavigate && _page?.HasNext == true;

    private void ExecuteNew(object? parameter)
    {
        if (!CanNew(parameter)) return;
        Run(BeginNew);
    }

    private bool CanNew(object? parameter) => CanNavigate && _page is not null;

    private void ExecuteEdit(object? parameter)
    {
        if (!CanEdit(parameter)) return;
        Run(BeginEditSelected);
    }

    private bool CanEdit(object? parameter) => CanMutate;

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

    private bool CanDelete(object? parameter) => CanMutate;

    private void ExecuteConfirmDelete(object? parameter)
    {
        if (!CanConfirmDelete(parameter)) return;
        Run(ConfirmDelete);
    }

    private bool CanConfirmDelete(object? parameter) => IsDeletePending;

    private void ExecuteCancelDelete(object? parameter)
    {
        if (!CanCancelDelete(parameter)) return;
        Run(CancelDelete);
    }

    private bool CanCancelDelete(object? parameter) => IsDeletePending;

    private void LoadPreviousPage() => LoadPage(Math.Max(0, _page!.Offset - SqliteDatabaseService.PageSize));
    private void LoadNextPage() => LoadPage(_page!.Offset + SqliteDatabaseService.PageSize);
    private void BeginNew() => BeginEdit(true);
    private void BeginEditSelected() => BeginEdit(false);

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException
            or FormatException or OverflowException or InvalidOperationException or ArgumentException)
        {
            StatusMessage = "操作失败：" + exception.Message;
        }
        finally { RefreshCommands(); }
    }

    private void Browse()
    {
        var dialog = new OpenFileDialog { Filter = "SQLite 数据库|*.db;*.sqlite;*.sqlite3|所有文件|*.*", CheckFileExists = true };
        if (dialog.ShowDialog() == true) { DatabasePath = dialog.FileName; OpenDatabase(); }
    }
    private void OpenDatabase()
    {
        var candidate = new SqliteDatabaseService(DatabasePath);
        var tables = candidate.GetTables();
        _service = candidate;SetTables(tables);
        OnPropertyChanged(nameof(OpenedPath));
    }
    private void RefreshTables() => SetTables(_service!.GetTables());
    private void SetTables(IReadOnlyList<string> tables)
    {
        var previous = SelectedTable;
        _page = null;_selectedRow = null;_selectedTable = null;Tables.Clear();
        foreach (var table in tables) Tables.Add(table);
        OnPropertyChanged(nameof(SelectedRow));OnPropertyChanged(nameof(SelectedTable));
        SelectedTable = Tables.FirstOrDefault(table => table == previous) ?? Tables.FirstOrDefault();
        OnPropertyChanged(nameof(HasTables));OnPropertyChanged(nameof(Rows));OnPropertyChanged(nameof(PageSummary));
        if (SelectedTable is null) StatusMessage = "数据库中没有可展示的数据表。";
    }
    private void LoadPage(int offset)
    {
        _page = null;_selectedRow = null;
        OnPropertyChanged(nameof(Rows));OnPropertyChanged(nameof(SelectedRow));OnPropertyChanged(nameof(PageSummary));
        if (_service is null || SelectedTable is null) return;
        var page = _service.ReadPage(SelectedTable, offset);
        if (page.Rows.Rows.Count == 0 && offset > 0) page = _service.ReadPage(SelectedTable, Math.Max(0, offset - SqliteDatabaseService.PageSize));
        _page = page;
        OnPropertyChanged(nameof(Rows));OnPropertyChanged(nameof(PageSummary));
        StatusMessage = page.CanEdit ? "已加载。选择记录后可修改或删除；BLOB 字段使用十六进制编辑。"
            : "已加载。无可用唯一行标识，修改和删除不可用。";
    }
    private void BeginEdit(bool creating)
    {
        var editingRow = creating ? null : SelectedRow!.Row;
        var fields = _page!.Columns.Where(column => !CanSetPassword || column.Name is not ("PasswordHash" or "PasswordSalt")).Select(column => new DatabaseFieldViewModel(column,
            creating ? null : editingRow![column.Name], creating)).ToList();
        NewPassword = string.Empty;
        _editingRow = editingRow;_isCreating = creating;_isEditing = true;Fields.Clear();
        foreach (var field in fields) Fields.Add(field);
        NotifyMode();StatusMessage = "请填写字段后保存，或取消放弃修改。默认值选项仅用于新增。";
    }
    private void Save()
    {
        var values = new Dictionary<string, object?>();
        foreach (var field in Fields.Where(field => !field.IsGenerated && !field.UseDefault))
        {
            try { values.Add(field.Name, field.ParseValue()); }
            catch (Exception exception) when (exception is FormatException or OverflowException)
            { throw new FormatException($"字段 {field.Name} 的值无效：{exception.Message}", exception); }
        }
        if (CanSetPassword)
        {
            // Tool 作为本地维护入口，可设置所有角色密码，但不存储明文密码。
            if (IsCreating && string.IsNullOrWhiteSpace(NewPassword)) throw new FormatException("新增用户必须填写密码。");
            if (!string.IsNullOrEmpty(NewPassword))
            {
                if (string.IsNullOrWhiteSpace(NewPassword) || NewPassword.Length < 6) throw new FormatException("密码长度不能少于 6 位。");
                var (hash, salt) = PasswordHasher.HashPassword(NewPassword);
                values["PasswordHash"] = hash;values["PasswordSalt"] = salt;
            }
        }
        if (IsCreating) _service!.Insert(_page!, values);
        else _service!.Update(_page!, _editingRow!, values);
        var offset = _page!.Offset;Cancel();ReloadAfterWrite(offset, "记录已保存并回读。");
    }
    private void Cancel()
    {
        NewPassword = string.Empty;
        _isEditing = false;_isCreating = false;_editingRow = null;Fields.Clear();
        NotifyMode();StatusMessage = "已取消编辑，未保存修改。";
    }
    private void RequestDelete()
    {
        // 确认期间冻结选择和导航，始终操作用户请求删除的原记录。
        _deleteRow = SelectedRow!.Row;_isDeletePending = true;NotifyMode();
        StatusMessage = "请确认删除所选记录；该操作将写入当前数据库。";
    }
    private void CancelDelete() { _isDeletePending = false;_deleteRow = null;NotifyMode();StatusMessage = "已取消删除。"; }
    private void ConfirmDelete()
    {
        _service!.Delete(_page!, _deleteRow!);var offset = _page!.Offset;
        CancelDelete();ReloadAfterWrite(offset, "记录已删除并回读。");
    }
    private void ReloadAfterWrite(int offset, string successMessage)
    {
        // 数据已经提交，回读失败不能误报为未写入，避免用户重复新增记录。
        try { LoadPage(offset);StatusMessage = successMessage; }
        catch (Exception exception) when (exception is SqliteException or IOException or InvalidOperationException)
        { StatusMessage = "数据已写入，但回读失败，请刷新：" + exception.Message; }
    }
    private void NotifyMode()
    {
        OnPropertyChanged(nameof(IsEditing));OnPropertyChanged(nameof(IsCreating));OnPropertyChanged(nameof(IsDeletePending));
        OnPropertyChanged(nameof(CanSetPassword));
        OnPropertyChanged(nameof(CanNavigate));OnPropertyChanged(nameof(EditorTitle));RefreshCommands();
    }
    private void RefreshCommands() { foreach (var command in _commands) command.RaiseCanExecuteChanged(); }
    #endregion
}
