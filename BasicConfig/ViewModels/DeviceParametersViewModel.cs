using System.Collections.ObjectModel;
using System.Windows.Input;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Mvvm;

namespace BasicConfig.ViewModels;

public sealed class DeviceParametersViewModel : ObservableObject
{
    private readonly BasicConfigService _configService;
    private string _statusMessage = string.Empty;

    public DeviceParametersViewModel(BasicConfigService configService)
    {
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
        RefreshCommand = new RelayCommand(_ => LoadParameters());
        LoadParameters();
    }

    public ObservableCollection<DeviceParameter> Parameters { get; } = [];

    public string ConfigPath => _configService.ConfigPath;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public ICommand RefreshCommand { get; }

    private void LoadParameters()
    {
        Parameters.Clear();
        foreach (var parameter in _configService.Load().Parameters)
        {
            Parameters.Add(parameter);
        }

        StatusMessage = $"共 {Parameters.Count} 个设备参数";
    }
}