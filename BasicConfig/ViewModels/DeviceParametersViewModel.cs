using System.Collections.ObjectModel;
using System.Windows.Input;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Mvvm;
using Common.Services;
using Language.Services;

namespace BasicConfig.ViewModels;

public sealed class DeviceParametersViewModel : ObservableObject, IDisposable
{
    public DeviceParametersViewModel(BasicConfigService configService, IUserService? users = null)
    {
        _users = users;
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
        RefreshCommand = new RelayCommand(
            ExecuteRefresh);
        SaveCommand = new RelayCommand(
            ExecuteSave,
            CanExecuteSave);
        CancelCommand = new RelayCommand(
            ExecuteCancel);
        LoadParameters();
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性

    private readonly BasicConfigService _configService;
    private readonly IUserService? _users;
    private string? _statusKey;
    // 草稿修改仅在保存成功后发布到运行参数，取消时可直接丢弃。
    private DeviceConfiguration? _draft;
    public event Action<bool>? CloseRequested;

    public ObservableCollection<DeviceParameter> Parameters { get; } = [];
    public string DeviceCode
    {
        get => Parameters.FirstOrDefault(parameter => parameter.Key == "DeviceCode")?.Value ?? string.Empty;
        set => SetInformation("DeviceCode", value, nameof(DeviceCode));
    }
    public string StationName
    {
        get => Parameters.FirstOrDefault(parameter => parameter.Key == "StationName")?.Value ?? string.Empty;
        set => SetInformation("StationName", value, nameof(StationName));
    }
    /// <summary>保存到设备配置的追溯编号；修改仅作用于窗口草稿。</summary>
    public string BatchNumber
    {
        get => Parameters.FirstOrDefault(parameter => parameter.Key == "BatchNumber")?.Value ?? string.Empty;
        set => SetInformation("BatchNumber", value, nameof(BatchNumber));
    }
    /// <summary>保存到设备配置的追溯编号；修改仅作用于窗口草稿。</summary>
    public string WaferNumber
    {
        get => Parameters.FirstOrDefault(parameter => parameter.Key == "WaferNumber")?.Value ?? string.Empty;
        set => SetInformation("WaferNumber", value, nameof(WaferNumber));
    }
    /// <summary>保存到设备配置的追溯编号；修改仅作用于窗口草稿。</summary>
    public string TapeNumber
    {
        get => Parameters.FirstOrDefault(parameter => parameter.Key == "TapeNumber")?.Value ?? string.Empty;
        set => SetInformation("TapeNumber", value, nameof(TapeNumber));
    }
    public bool HasParameters => Parameters.Count > 0;

    public string ConfigPath => _configService.ConfigPath;

    public string StatusMessage => _statusKey is null
        ? $"{LanguageManager.GetString("Parameter_Count")}: {Parameters.Count}"
        : LanguageManager.GetString(_statusKey);

    #endregion

    #region 命令

    public ICommand RefreshCommand { get; }
    public RelayCommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    #endregion

    #region 方法

    /// <summary>重新加载已保存的设备参数，替换当前编辑草稿。</summary>
    private void ExecuteRefresh(object? parameter) => LoadParameters();

    /// <summary>仅在设备参数草稿已加载且具备编辑权限时允许保存。</summary>
    private bool CanExecuteSave(object? parameter)
    {
        return _draft is not null && (_users is null || _users.HasPermission("DeviceParameters"));
    }

    /// <summary>通知窗口取消编辑并关闭，不保存当前草稿。</summary>
    private void ExecuteCancel(object? parameter) => CloseRequested?.Invoke(false);

    /// <summary>更新草稿中的基础信息或追溯编号，缺少对应参数时补入草稿及显示集合。</summary>
    private void SetInformation(string key, string value, string propertyName)
    {
        if (_draft is null) return;
        var parameter = Parameters.FirstOrDefault(item => item.Key == key);
        if (parameter is null)
        {
            parameter = new DeviceParameter { Key = key, DisplayName = key, Category = "基础信息" };
            _draft.Parameters.Add(parameter);
            Parameters.Add(parameter);
        }
        parameter.Value = value;
        OnPropertyChanged(propertyName);
    }

    /// <summary>核对编辑权限和设备必填信息，保存草稿成功后通知窗口确认关闭。</summary>
    private void ExecuteSave(object? parameter)
    {
        if (_users is not null && !_users.HasPermission("DeviceParameters"))
        {
            _statusKey = "Permission_Denied";
            NotifyContent();
            return;
        }
        if (_draft is null) return;
        if (string.IsNullOrWhiteSpace(DeviceCode) || string.IsNullOrWhiteSpace(StationName))
        {
            _statusKey = "Parameter_DeviceRequired";
            NotifyContent();
            return;
        }
        try
        {
            _configService.Save(_draft);
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            _statusKey = "Parameter_SaveFailed";
            NotifyContent();
            return;
        }
        CloseRequested?.Invoke(true);
    }

    /// <summary>刷新访问权限并读取设备参数草稿，拒绝访问或读取失败时显示对应状态。</summary>
    private void LoadParameters()
    {
        _draft = null;
        Parameters.Clear();
        _statusKey = null;
        _users?.RefreshAccess();
        if (_users is not null && !_users.HasPermission("DeviceParametersView"))
        {
            _statusKey = "Permission_Denied";
            NotifyContent();
            return;
        }
        try
        {
            _draft = _configService.Load();
            foreach (var parameter in _draft.Parameters) Parameters.Add(parameter);
            NotifyContent();
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            _statusKey = "Parameter_LoadFailed";
            NotifyContent();
        }
    }

    /// <summary>同步基础信息、追溯编号及状态显示，并重新判断保存命令是否可用。</summary>
    private void NotifyContent()
    {
        SaveCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(DeviceCode));
        OnPropertyChanged(nameof(StationName));
        OnPropertyChanged(nameof(BatchNumber));
        OnPropertyChanged(nameof(WaferNumber));
        OnPropertyChanged(nameof(TapeNumber));
        OnPropertyChanged(nameof(HasParameters));
        OnPropertyChanged(nameof(StatusMessage));
    }

    /// <summary>语言切换后刷新设备参数页面的状态及相关绑定。</summary>
    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        NotifyContent();
    }

    /// <summary>解除语言变化订阅，结束设备参数页面的通知监听。</summary>
    public void Dispose() => LanguageManager.LanguageChanged -= OnLanguageChanged;

    #endregion
}
