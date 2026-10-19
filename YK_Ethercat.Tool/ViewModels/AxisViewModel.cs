using System.Globalization;
using System.Text.Json;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>轴控制页固定轴号与请求参数，复用主窗口的硬件会话、确认流程和状态反馈。</summary>
public sealed class AxisViewModel : ObservableObject
{
    internal AxisViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner;
        _session = session;
        ReadAllAxesCommand = new AsyncRelayCommand(
            ExecuteReadAllAxes,
            CanReadAllAxes,
            _owner.ReportError);
        HomeCommand = new AsyncRelayCommand(
            ExecuteHome,
            CanHome,
            _owner.ReportError);
        MoveRelativeCommand = new AsyncRelayCommand(
            ExecuteMoveRelative,
            CanMoveRelative,
            _owner.ReportError);
        MoveAbsoluteCommand = new AsyncRelayCommand(
            ExecuteMoveAbsolute,
            CanMoveAbsolute,
            _owner.ReportError);
        MoveVelocityCommand = new AsyncRelayCommand(
            ExecuteMoveVelocity,
            CanMoveVelocity,
            _owner.ReportError);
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
    private string _axisIndex = string.Empty;
    private IReadOnlyList<string> _axisNumbers = Array.Empty<string>();
    private string _axisListMessage = "请连接控制器后读取所有轴。";
    private bool _axisListLoaded;
    private string _relativeDistance = "0";
    private string _absolutePosition = "0";
    private string _velocity = "100";
    private string _velocityDirection = "正向";
    private string? _homeConfigJson;
    public IReadOnlyList<string> AxisNumbers { get => _axisNumbers; private set => SetProperty(ref _axisNumbers, value); }
    public string AxisListMessage { get => _axisListMessage; private set => SetProperty(ref _axisListMessage, value); }
    public IReadOnlyList<string> VelocityDirections { get; } = new[] { "正向", "负向" };
    public string RelativeDistance
    {
        get => _relativeDistance;
        set => SetMotionInput(ref _relativeDistance, value, nameof(RelativeDistance));
    }
    public string AbsolutePosition
    {
        get => _absolutePosition;
        set => SetMotionInput(ref _absolutePosition, value, nameof(AbsolutePosition));
    }
    public string Velocity
    {
        get => _velocity;
        set => SetMotionInput(ref _velocity, value, nameof(Velocity));
    }
    public string VelocityDirection
    {
        get => _velocityDirection;
        set => SetMotionInput(ref _velocityDirection, value, nameof(VelocityDirection));
    }
    public string DistanceValidationMessage => TryGetFiniteNumber(RelativeDistance, out _) ? "" : "相对距离必须为有限数值。";
    public string PositionValidationMessage => TryGetFiniteNumber(AbsolutePosition, out _) ? "" : "目标位置必须为有限数值。";
    public string VelocityValidationMessage => TryGetFiniteNumber(Velocity, out var speed) && speed > 0 ? "" : "运行速度必须为大于零的有限数值。";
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
            if (!IsEditable || !SetProperty(ref _axisIndex, value ?? string.Empty)) return;
            // 切换目标后旧轴的快照不再适用；忙碌或待确认时禁止改变请求目标。
            ClearReadResults();
            RefreshState();
        }
    }
    public string AxisValidationMessage => TryGetAxis(out _) ? string.Empty : "请读取轴列表并选择有效轴号。";
    public string CurrentPosition { get => _currentPosition; private set => SetProperty(ref _currentPosition, value); }
    public string StatusJson { get => _statusJson; private set => SetProperty(ref _statusJson, value); }
    #endregion

    #region 命令
    public AsyncRelayCommand ReadAllAxesCommand { get; }
    public AsyncRelayCommand HomeCommand { get; }
    public AsyncRelayCommand MoveRelativeCommand { get; }
    public AsyncRelayCommand MoveAbsoluteCommand { get; }
    public AsyncRelayCommand MoveVelocityCommand { get; }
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
    /// <summary>参数只在空闲时编辑；无效输入保留在界面并禁用对应运动指令。</summary>
    private void SetMotionInput(ref string field, string value, string propertyName)
    {
        if (!IsEditable || !SetProperty(ref field, value, propertyName)) return;
        RefreshMotionCommands();
    }

    private static bool TryGetFiniteNumber(string text, out double value)
    {
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    private bool CanReadAllAxes(object? parameter)
    {
        return IsEditable && IsConnected && _session.Commands.Any(command => command.Key == "Axis.GetAxisList");
    }

    /// <summary>重新读取前使旧列表失效；失败时不继续使用已经过期的轴号。</summary>
    private Task ExecuteReadAllAxes(object? parameter)
    {
        AxisNumbers = Array.Empty<string>();
        _axisListLoaded = true;
        AxisIndex = string.Empty;
        AxisListMessage = "尚未取得轴列表，请读取所有轴。";
        return _owner.RunAsync("读取所有轴", ReadAllAxes, completed: UpdateAxisNumbers);
    }

    private string ReadAllAxes()
    {
        return _session.Execute("Axis.GetAxisList", "{}");
    }

    /// <summary>列表由控制器实际返回，保留稀疏轴号；空列表不补造轴 0。</summary>
    private void UpdateAxisNumbers(string result)
    {
        var axes = JsonSerializer.Deserialize<uint[]>(result) ?? throw new InvalidOperationException("控制器未返回有效轴列表。");
        if (axes.Any(axis => axis >= _session.AxisCapacity) || axes.Distinct().Count() != axes.Length)
        {
            throw new InvalidOperationException("控制器返回的轴列表包含越界或重复轴号。");
        }
        AxisNumbers = axes.Select(axis => axis.ToString(CultureInfo.InvariantCulture)).ToArray();
        // 回调发生在共享任务仍忙碌时，直接更新选择并显式通知，避免编辑门槛丢弃新轴号。
        _axisIndex = AxisNumbers.FirstOrDefault() ?? string.Empty;
        OnPropertyChanged(nameof(AxisIndex));
        ClearReadResults();
        AxisListMessage = axes.Length == 0 ? "控制器未配置可用轴。" : $"已读取 {axes.Length} 个轴。";
    }

    private bool CanHome(object? parameter)
    {
        return CanUseAxisCommand("Axis.StartHome") && CanUseAxisCommand("Axis.GetHomeConfig");
    }

    private bool CanMoveRelative(object? parameter)
    {
        return CanUseAxisCommand("Axis.MoveRelative") && TryGetFiniteNumber(RelativeDistance, out _);
    }

    private bool CanMoveAbsolute(object? parameter)
    {
        return CanUseAxisCommand("Axis.MoveAbsolute") && TryGetFiniteNumber(AbsolutePosition, out _);
    }

    private bool CanMoveVelocity(object? parameter)
    {
        return CanUseAxisCommand("Axis.MoveVelocity") && TryGetFiniteNumber(Velocity, out var speed)
            && speed > 0 && VelocityDirections.Contains(VelocityDirection);
    }

    /// <summary>先读取该轴已有回零配置，再固定轴号和配置进入确认流程；读取失败不启动回零。</summary>
    private async Task ExecuteHome(object? parameter)
    {
        var axis = GetAxis();
        _homeConfigJson = null;
        await ReadAxisValue("Axis.GetHomeConfig", StoreHomeConfig);
        if (_homeConfigJson is null) return;
        var config = JsonSerializer.Deserialize<JsonElement>(_homeConfigJson);
        var json = JsonSerializer.Serialize(new { axisIndex = axis, config });
        await _owner.RequestDiagnosticCommand("Axis.StartHome", json);
    }

    private void StoreHomeConfig(string result)
    {
        _homeConfigJson = result;
    }

    /// <summary>相对和绝对运动使用控制器现有运动曲线，不改写轴参数。</summary>
    private Task ExecuteMoveRelative(object? parameter)
    {
        if (!TryGetFiniteNumber(RelativeDistance, out var distance)) throw new ArgumentException(DistanceValidationMessage);
        return _owner.RequestDiagnosticCommand("Axis.MoveRelative", JsonSerializer.Serialize(new { axisIndex = GetAxis(), distance }));
    }

    private Task ExecuteMoveAbsolute(object? parameter)
    {
        if (!TryGetFiniteNumber(AbsolutePosition, out var position)) throw new ArgumentException(PositionValidationMessage);
        return _owner.RequestDiagnosticCommand("Axis.MoveAbsolute", JsonSerializer.Serialize(new { axisIndex = GetAxis(), position }));
    }

    /// <summary>速度保持正值，方向单独编码，确认前固定完整请求。</summary>
    private Task ExecuteMoveVelocity(object? parameter)
    {
        if (!TryGetFiniteNumber(Velocity, out var velocity) || velocity <= 0 || !VelocityDirections.Contains(VelocityDirection))
        {
            throw new ArgumentException("请输入有效运行速度并选择运动方向。");
        }
        var direction = VelocityDirection == "正向" ? "YKE_DIRECTION_POSITIVE" : "YKE_DIRECTION_NEGATIVE";
        return _owner.RequestDiagnosticCommand("Axis.MoveVelocity", JsonSerializer.Serialize(new { axisIndex = GetAxis(), velocity, direction }));
    }

    /// <summary>只刷新参数相关命令，不触发硬件读取或启动运动。</summary>
    private void RefreshMotionCommands()
    {
        OnPropertyChanged(nameof(DistanceValidationMessage));
        OnPropertyChanged(nameof(PositionValidationMessage));
        OnPropertyChanged(nameof(VelocityValidationMessage));
        HomeCommand.RaiseCanExecuteChanged();
        MoveRelativeCommand.RaiseCanExecuteChanged();
        MoveAbsoluteCommand.RaiseCanExecuteChanged();
        MoveVelocityCommand.RaiseCanExecuteChanged();
    }

    /// <summary>轴范围来自当前会话控制器，禁止沿用某一厂商的静态容量。</summary>
    private bool TryGetAxis(out uint axis)
    {
        return uint.TryParse(AxisIndex, NumberStyles.None, CultureInfo.InvariantCulture, out axis)
            && axis < _session.AxisCapacity && (!_axisListLoaded || AxisNumbers.Contains(AxisIndex));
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

    /// <summary>读取复用主窗口任务跟踪，退出时等待真实调用完成，状态提示包含固定轴号。</summary>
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

    /// <summary>去使能按既有指令规则直接下发，结果进入底栏状态。</summary>
    private Task ExecutePowerOff(object? parameter)
    {
        return _owner.RequestDiagnosticCommand("Axis.PowerOff", GetAxisParameters());
    }

    /// <summary>清报警通过共享确认入口执行，保持既有设备变更确认规则。</summary>
    private Task ExecuteClearAlarm(object? parameter)
    {
        return _owner.RequestDiagnosticCommand("Axis.ClearAxisWarn", GetAxisParameters());
    }

    /// <summary>固定轴号后提交停止请求，不改变其他页面的操作目标。</summary>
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
        if (!IsConnected)
        {
            ClearReadResults();
            if (_axisListLoaded)
            {
                _axisIndex = string.Empty;
                OnPropertyChanged(nameof(AxisIndex));
            }
            AxisNumbers = Array.Empty<string>();
            _axisListLoaded = false;
            AxisListMessage = "请连接控制器后读取所有轴。";
        }
        ReadAllAxesCommand.RaiseCanExecuteChanged();
        RefreshMotionCommands();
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
