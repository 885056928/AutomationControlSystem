using System.Collections.ObjectModel;
using System.ComponentModel;
using Common.Mvvm;
using BasicConfig.Models;
using BasicConfig.Services;
using Pages.Models;
using System.IO;
using Motion.Models;
using RunTimeData.Models;

namespace Pages.ViewModels;

public sealed class IoControlViewModel : ObservableObject, IDisposable
{
    #region 属性
    private const string Permission = "IOControl";
    private readonly IoConfigService _configuration;
    private List<IoPointConfiguration> _inputConfiguration = [];
    private List<IoPointConfiguration> _outputConfiguration = [];
    private string _configurationMessage = string.Empty;
    private ConfiguredIoPoint? _selectedOutput;
    public string ConfigurationMessage { get => _configurationMessage; private set => SetProperty(ref _configurationMessage, value); }
    public MotionControlSessionViewModel Session { get; }
    public ObservableCollection<ConfiguredIoPoint> Inputs { get; } = [];
    public ObservableCollection<ConfiguredIoPoint> Outputs { get; } = [];
    public ConfiguredIoPoint? SelectedOutput
    {
        get => _selectedOutput;
        set { if (value is not null && !Outputs.Contains(value)) return; if (SetProperty(ref _selectedOutput, value)) RefreshAccess(); }
    }
    public bool IsIoSupported => Session.Snapshot.DigitalIo.IsSupported;
    public bool HasInputs => Inputs.Count > 0;
    public bool HasOutputs => Outputs.Count > 0;
    private bool CanWrite => CanWritePoint(SelectedOutput);
    private IEnumerable<AsyncRelayCommand> Commands => [ConnectCommand, DisconnectCommand, RefreshCommand, SetOutputOnCommand, SetOutputOffCommand, ToggleOutputCommand, EmergencyStopCommand];
    #endregion

    #region 命令
    public AsyncRelayCommand ConnectCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand SetOutputOnCommand { get; }
    public AsyncRelayCommand SetOutputOffCommand { get; }
    public AsyncRelayCommand ToggleOutputCommand { get; }
    public AsyncRelayCommand EmergencyStopCommand { get; }
    #endregion

    #region 方法
    public IoControlViewModel(MotionControlSessionViewModel session, IoConfigService? configuration = null)
    {
        Session = session;
        _configuration = configuration ?? new IoConfigService();
        ConnectCommand = Session.CreateCommand(Permission, token => Session.Manager.ConnectAsync(token), () => !Session.IsConnected);
        DisconnectCommand = Session.CreateCommand(Permission, token => Session.Manager.DisconnectAsync(token), () => Session.IsConnected);
        RefreshCommand = Session.CreateCommand(Permission, async token =>
        {
            if (!LoadConfiguration()) return MotionOperationResult.Failed(ConfigurationMessage);
            await Session.Manager.RefreshRuntimeDataAsync(token);
            return MotionOperationResult.Ok("Refreshed");
        });
        SetOutputOnCommand = Session.CreateCommand(Permission, token => Session.Manager.WriteDigitalOutputAsync(SelectedOutput!.RuntimePointId!, !SelectedOutput.Configuration.Reverse, token), () => CanWrite);
        SetOutputOffCommand = Session.CreateCommand(Permission, token => Session.Manager.WriteDigitalOutputAsync(SelectedOutput!.RuntimePointId!, SelectedOutput.Configuration.Reverse, token), () => CanWrite);
        ToggleOutputCommand = new AsyncRelayCommand(ToggleOutputAsync,
            parameter => Session.NormalAvailable(Permission) && parameter is ConfiguredIoPoint point && CanWritePoint(point),
            _ => Session.SetStatus("Motion_Failed"));
        EmergencyStopCommand = Session.CreateCommand(Permission, token => Session.Manager.EmergencyStopAsync(token), () => Session.IsConnected, true);
        Session.PropertyChanged += OnSessionChanged;
        LoadConfiguration();
    }
    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(Session.Snapshot) or nameof(Session.IsStateConfirmed)) ReloadIo();
        RefreshAccess();
    }
    private void ReloadIo()
    {
        var id = SelectedOutput?.PointId;
        Inputs.Clear(); Outputs.Clear();
        AddConfiguredPoints(_inputConfiguration, DigitalIoDirection.Input, Inputs);
        AddConfiguredPoints(_outputConfiguration, DigitalIoDirection.Output, Outputs);
        SelectedOutput = Outputs.FirstOrDefault(point => point.PointId == id) ?? Outputs.FirstOrDefault();
        OnPropertyChanged(nameof(IsIoSupported));
        OnPropertyChanged(nameof(HasInputs));
        OnPropertyChanged(nameof(HasOutputs));
    }
    private bool CanWritePoint(ConfiguredIoPoint? point) => Session.IsConnected && Session.IsStateConfirmed && IsIoSupported &&
        point is { Direction: DigitalIoDirection.Output, IsMapped: true, Configuration.IsEnabled: true, Value: not null } &&
        Outputs.Contains(point) && !Session.Snapshot.EmergencyStopActive;

    private async Task ToggleOutputAsync(object? parameter)
    {
        if (parameter is not ConfiguredIoPoint point || !CanWritePoint(point)) return;
        // 捕获点击行的地址与逻辑值，不用当前选中行推断目标，也不提前显示请求值。
        var logicalValue = !point.Value!.Value;
        var physicalValue = logicalValue != point.Configuration.Reverse;
        await Session.ExecuteAsync(Permission, token => Session.Manager.WriteDigitalOutputAsync(point.RuntimePointId!, physicalValue, token));
    }

    private bool LoadConfiguration()
    {
        try
        {
            // 页面只读取既有配置；缺失或损坏不能用控制卡默认点位代替现场配置。
            if (!File.Exists(_configuration.InputConfigPath)) throw new IOException($"IO 配置文件不存在：{_configuration.InputConfigPath}");
            if (!File.Exists(_configuration.OutputConfigPath)) throw new IOException($"IO 配置文件不存在：{_configuration.OutputConfigPath}");
            var inputs = _configuration.LoadInputs();
            var outputs = _configuration.LoadOutputs();
            ValidateConfiguration(inputs); ValidateConfiguration(outputs);
            _inputConfiguration = inputs; _outputConfiguration = outputs;
            ConfigurationMessage = string.Empty;
            ReloadIo();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _inputConfiguration = []; _outputConfiguration = [];
            ConfigurationMessage = "IO 配置加载失败：" + exception.Message;
            ReloadIo();
            return false;
        }
    }
    private static void ValidateConfiguration(List<IoPointConfiguration> points)
    {
        if (points.Any(point => point is null || string.IsNullOrWhiteSpace(point.Id)) ||
            points.Select(point => point.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != points.Count)
            throw new IOException("IO 配置包含空点位、空编号或重复编号。");
    }
    private void AddConfiguredPoints(IEnumerable<IoPointConfiguration> configurations, DigitalIoDirection direction,
        ObservableCollection<ConfiguredIoPoint> target)
    {
        foreach (var configuration in configurations)
        {
            // 只按方向和完整编号匹配，禁止按列表位置或名称猜测真实输出地址。
            var matches = Session.Snapshot.DigitalIo.Points.Where(point => point.Direction == direction &&
                string.Equals(point.PointId, configuration.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
            var runtime = matches.Length == 1 ? matches[0] : null;
            target.Add(new ConfiguredIoPoint
            {
                Configuration = configuration,
                Direction = direction,
                RuntimePointId = runtime?.PointId,
                Value = runtime is not null && IsIoSupported && Session.IsConnected && Session.IsStateConfirmed
                    ? runtime.Value != configuration.Reverse : null
            });
        }
    }
    public void RefreshAccess() { foreach (var command in Commands) command.RaiseCanExecuteChanged(); }
    public void Dispose() => Session.PropertyChanged -= OnSessionChanged;
    #endregion
}
