using System.Globalization;
using System.Text.Json;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>轴控制页固定轴号与请求参数，复用主窗口的硬件会话、确认流程和日志。</summary>
public sealed class AxisViewModel : ObservableObject
{
    internal AxisViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner;
        _session = session;
        ReadPositionCommand = new AsyncRelayCommand(
            ExecuteReadPosition,
            CanReadPosition,
            _owner.ReportError);
        ReadStatusCommand = new AsyncRelayCommand(
            ExecuteReadStatus,
            CanReadStatus,
            _owner.ReportError);
        PowerOnCommand = new AsyncRelayCommand(
            ExecutePowerOn,
            CanPowerOn,
            _owner.ReportError);
        PowerOffCommand = new AsyncRelayCommand(
            ExecutePowerOff,
            CanPowerOff,
            _owner.ReportError);
        ClearAlarmCommand = new AsyncRelayCommand(
            ExecuteClearAlarm,
            CanClearAlarm,
            _owner.ReportError);
        StopCommand = new AsyncRelayCommand(
            ExecuteStop,
            CanStop,
            _owner.ReportError);
    }

    #region 属性
    private readonly MainWindowViewModel _owner;
    private readonly YkDiagnosticSession _session;
    private string _axisIndex = "0";
    private string _currentPosition = "--";
    private string _statusJson = "尚未读取当前轴状态。";
    public bool IsEditable => _owner.IsEditable;
    public bool IsConnected => _session.IsConnected;
    public bool IsConfirmationPending => _owner.IsConfirmationPending;
    public string PendingSummary => _owner.PendingSummary;
    public string AxisIndex
    {
        get => _axisIndex;
        set
        {
            if (!IsEditable || !SetProperty(ref _axisIndex, value)) return;
            // 切换目标后旧轴的快照不再适用；忙碌或待确认时禁止改变请求目标。
            ClearReadResults();
            RefreshState();
        }
    }
    public string AxisValidationMessage => TryGetAxis(out _) ? string.Empty : "请输入控制器范围内的有效轴号。";
    public string CurrentPosition { get => _currentPosition; private set => SetProperty(ref _currentPosition, value); }
    public string StatusJson { get => _statusJson; private set => SetProperty(ref _statusJson, value); }
    #endregion

    #region 命令
    public AsyncRelayCommand ReadPositionCommand { get; }
    public AsyncRelayCommand ReadStatusCommand { get; }
    public AsyncRelayCommand PowerOnCommand { get; }
    public AsyncRelayCommand PowerOffCommand { get; }
    public AsyncRelayCommand ClearAlarmCommand { get; }
    public AsyncRelayCommand StopCommand { get; }
    public AsyncRelayCommand ConfirmCommand => _owner.ConfirmCommand;
    public RelayCommand CancelCommand => _owner.CancelCommand;
    #endregion

    #region 方法
    /// <summary>轴范围来自当前会话控制器，禁止沿用某一厂商的静态容量。</summary>
    private bool TryGetAxis(out uint axis)
    {
        return uint.TryParse(AxisIndex, NumberStyles.None, CultureInfo.InvariantCulture, out axis)
            && axis < _session.AxisCapacity;
    }

    /// <summary>在实际请求边界再次校验目标，避免无效轴号进入硬件管控。</summary>
    private uint GetAxis()
    {
        if (!TryGetAxis(out var axis)) throw new ArgumentException("轴号超出当前控制器范围。");
        return axis;
    }

    /// <summary>固定当前轴号为 JSON 参数，后续确认和后台执行不再读取可变输入。</summary>
    private string GetAxisParameters()
    {
        return JsonSerializer.Serialize(new { axisIndex = GetAxis() });
    }

    /// <summary>普通操作仅在连接可用、目标有效且控制器支持该指令时启用。</summary>
    private bool CanUseAxisCommand(string key)
    {
        return IsEditable && IsConnected && TryGetAxis(out _)
            && _session.Commands.Any(command => command.Key == key);
    }

    private bool CanReadPosition(object? parameter) => CanUseAxisCommand("Axis.ReadAxisActualPosition");
    private bool CanReadStatus(object? parameter) => CanUseAxisCommand("Axis.ReadAxisStatusBase");
    private bool CanPowerOn(object? parameter) => CanUseAxisCommand("Axis.PowerOn");
    private bool CanPowerOff(object? parameter) => CanUseAxisCommand("Axis.PowerOff");
    private bool CanClearAlarm(object? parameter) => CanUseAxisCommand("Axis.ClearAxisWarn");

    /// <summary>停止允许在其他调用忙碌时排队，执行仍遵循原有 SDK 串行边界。</summary>
    private bool CanStop(object? parameter)
    {
        return !_owner.IsClosing && IsConnected && TryGetAxis(out _);
    }

    /// <summary>先清除旧位置，读取失败时不把旧快照继续当作本次结果。</summary>
    private Task ExecuteReadPosition(object? parameter)
    {
        CurrentPosition = "--";
        return ReadAxisValue("Axis.ReadAxisActualPosition", UpdatePosition);
    }

    /// <summary>读取所选轴的基本状态，保持 SDK 字段和值供工程测试核对。</summary>
    private Task ExecuteReadStatus(object? parameter)
    {
        StatusJson = "尚未读取当前轴状态。";
        return ReadAxisValue("Axis.ReadAxisStatusBase", UpdateStatus);
    }

    /// <summary>读取复用主窗口任务跟踪，退出时等待真实调用完成，日志包含固定轴号。</summary>
    private Task ReadAxisValue(string key, Action<string> completed)
    {
        var json = GetAxisParameters();
        return _owner.RunAsync(
            key + " " + json,
            () => _session.Execute(key, json),
            completed: completed);
    }

    /// <summary>底层实际位置返回数字；不将读取失败转换成零位置。</summary>
    private void UpdatePosition(string result)
    {
        CurrentPosition = JsonSerializer.Deserialize<double>(result).ToString("G", CultureInfo.InvariantCulture);
    }

    private void UpdateStatus(string result) => StatusJson = result;

    /// <summary>使能沿用既有确认规则，确认前不触发 SDK 调用。</summary>
    private Task ExecutePowerOn(object? parameter)
    {
        return _owner.RequestDiagnosticCommand("Axis.PowerOn", GetAxisParameters());
    }

    /// <summary>去使能按既有指令规则直接下发，结果进入统一日志。</summary>
    private Task ExecutePowerOff(object? parameter)
    {
        return _owner.RequestDiagnosticCommand("Axis.PowerOff", GetAxisParameters());
    }

    /// <summary>清报警通过共享确认入口执行，保持指令页相同的设备变更规则。</summary>
    private Task ExecuteClearAlarm(object? parameter)
    {
        return _owner.RequestDiagnosticCommand("Axis.ClearAxisWarn", GetAxisParameters());
    }

    /// <summary>固定轴号后提交停止请求，不改变原轴指令页的选择和参数草稿。</summary>
    private Task ExecuteStop(object? parameter)
    {
        var axis = GetAxis();
        return _owner.RunAsync(
            "停止轴 " + axis,
            () => StopAxis(axis),
            interrupt: true);
    }

    /// <summary>停止经过当前 Hardware 会话；SDK 返回不代表轴已实际停止。</summary>
    private string StopAxis(uint axis)
    {
        _session.StopAxis(axis);
        return "停止指令已发送，请读取轴状态确认。";
    }

    private void ClearReadResults()
    {
        CurrentPosition = "--";
        StatusJson = "尚未读取当前轴状态。";
    }

    /// <summary>同步全局忙碌、连接与确认状态；断开或冷复位后清除失效快照。</summary>
    internal void RefreshState()
    {
        if (!IsConnected) ClearReadResults();
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(AxisValidationMessage));
        OnPropertyChanged(nameof(IsConfirmationPending));
        OnPropertyChanged(nameof(PendingSummary));
        ReadPositionCommand.RaiseCanExecuteChanged();
        ReadStatusCommand.RaiseCanExecuteChanged();
        PowerOnCommand.RaiseCanExecuteChanged();
        PowerOffCommand.RaiseCanExecuteChanged();
        ClearAlarmCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
    }
    #endregion
}
