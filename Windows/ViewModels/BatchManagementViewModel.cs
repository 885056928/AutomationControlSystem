using BasicConfig.Services;
using Common.Mvvm;
using Common.Services;
using Language.Services;
using System.IO;

namespace Windows.ViewModels;

public sealed class BatchManagementViewModel : ObservableObject, IDisposable
{
    public BatchManagementViewModel(BasicConfigService configuration, IUserService users)
    {
        _configuration = configuration;
        _users = users;
        CreateBatchCommand = new RelayCommand(
            ExecuteCreateBatch,
            CanExecuteCreateBatch);
        CloseCommand = new RelayCommand(
            ExecuteClose);
        try
        {
            if (!_users.HasPermission("DeviceParametersView")) _statusKey = "Permission_Denied";
            else CurrentBatchNumber = configuration.Load().Parameters.Single(p => p.Key == "BatchNumber").Value;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _statusKey = "Parameter_LoadFailed";
        }
        _users.AccessChanged += OnAccessChanged;
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性

    private readonly BasicConfigService _configuration;
    private readonly IUserService _users;
    private string _newBatchNumber = string.Empty;
    private string? _statusKey;
    public string CurrentBatchNumber { get; private set; } = string.Empty;
    public event Action<bool>? CloseRequested;
    public string StatusMessage => _statusKey is null ? string.Empty : LanguageManager.GetString(_statusKey);
    public string NewBatchNumber
    {
        get => _newBatchNumber;
        set
        {
            if (SetProperty(ref _newBatchNumber, value)) CreateBatchCommand.RaiseCanExecuteChanged();
        }
    }

    #endregion

    #region 命令

    public RelayCommand CreateBatchCommand { get; }
    public RelayCommand CloseCommand { get; }

    #endregion

    #region 方法

    private bool CanExecuteCreateBatch(object? parameter)
    {
        return _users.HasPermission("DeviceParametersView") && _users.HasPermission("DeviceParameters")
            && string.IsNullOrWhiteSpace(CurrentBatchNumber) && !string.IsNullOrWhiteSpace(NewBatchNumber);
    }

    private void ExecuteClose(object? parameter) => CloseRequested?.Invoke(false);

    private void ExecuteCreateBatch(object? parameter)
    {
        if (!_users.HasPermission("DeviceParametersView") || !_users.HasPermission("DeviceParameters")) { ShowStatus("Permission_Denied"); return; }
        if (string.IsNullOrWhiteSpace(NewBatchNumber)) { ShowStatus("Batch_NumberRequired"); return; }
        try
        {
            // 保存时重新读取配置，避免覆盖窗口打开后其他入口保存的参数或已有批次。
            var configuration = _configuration.Load();
            var batch = configuration.Parameters.Single(p => p.Key == "BatchNumber");
            if (!string.IsNullOrWhiteSpace(batch.Value)) { ShowStatus("Batch_AlreadyExists"); return; }
            batch.Value = NewBatchNumber.Trim();
            _configuration.Save(configuration);
            CurrentBatchNumber = batch.Value;
            OnPropertyChanged(nameof(CurrentBatchNumber));
            CreateBatchCommand.RaiseCanExecuteChanged();
            CloseRequested?.Invoke(true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowStatus("Parameter_SaveFailed");
        }
    }

    private void ShowStatus(string key) { _statusKey = key; OnPropertyChanged(nameof(StatusMessage)); }
    private void OnAccessChanged(object? sender, EventArgs args) => CreateBatchCommand.RaiseCanExecuteChanged();
    private void OnLanguageChanged(object? sender, EventArgs args) => OnPropertyChanged(nameof(StatusMessage));
    public void Dispose()
    {
        _users.AccessChanged -= OnAccessChanged;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }

    #endregion
}
