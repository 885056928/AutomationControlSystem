using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>轴控制页固定轴号与请求参数，复用主窗口的硬件会话、任务跟踪和状态反馈。</summary>
public sealed class AxisViewModel : ObservableObject
{
    internal AxisViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner;
        _session = session;
        RelativeMotion = new AxisMotionParametersViewModel(CanEditMotionParameters, OnMotionParametersChanged);
        AbsoluteMotion = new AxisMotionParametersViewModel(CanEditMotionParameters, OnMotionParametersChanged);
        VelocityMotion = new AxisMotionParametersViewModel(CanEditMotionParameters, OnMotionParametersChanged);
        ReciprocatingMotion = new AxisMotionParametersViewModel(CanEditMotionParameters, OnMotionParametersChanged);
        HomeMotion = new AxisHomeParametersViewModel(CanEditMotionParameters, OnMotionParametersChanged);
        SelectAxisCommand = new AsyncRelayCommand(
            ExecuteSelectAxis,
            CanSelectAxis,
            _owner.ReportError);
        RefreshAxisCommand = new AsyncRelayCommand(
            ExecuteRefreshAxis,
            CanRefreshAxis,
            _owner.ReportError);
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
        ReciprocateCommand = new AsyncRelayCommand(
            ExecuteReciprocate,
            CanReciprocate,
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
        _automaticReadTimer.Tick += OnAutomaticReadTick;
    }

    #region 属性
    private readonly MainWindowViewModel _owner;
    private readonly YkDiagnosticSession _session;
    // 本机诊断页面采用 500ms，兼顾观察响应与 SDK 调用负载；一次读取完成后再计算下一轮。
    private static readonly TimeSpan AutomaticReadInterval = TimeSpan.FromMilliseconds(500);
    private readonly DispatcherTimer _automaticReadTimer = new(DispatcherPriority.Background) { Interval = AutomaticReadInterval };
    private bool _pageActive;
    private bool _automaticReadRunning;
    private bool _isAxisDropDownOpen;
    private bool _isVelocityDirectionDropDownOpen;
    public bool IsAxisDropDownOpen
    {
        get => _isAxisDropDownOpen;
        set
        {
            if (SetProperty(ref _isAxisDropDownOpen, value)) UpdateAutomaticReadSchedule();
        }
    }
    public bool IsVelocityDirectionDropDownOpen
    {
        get => _isVelocityDirectionDropDownOpen;
        set
        {
            if (SetProperty(ref _isVelocityDirectionDropDownOpen, value)) UpdateAutomaticReadSchedule();
        }
    }


    private string _axisIndex = string.Empty;
    private IReadOnlyList<string> _axisNumbers = Array.Empty<string>();
    private string _axisListMessage = "请连接控制器后读取所有轴。";
    private bool _axisListLoaded;
    private Task _pageEntryTask = Task.CompletedTask;
    private string _relativeDistance = "0";
    private string _absolutePosition = "0";
    private bool _isMotionEditorFocused;
    private int _selectedMotionTab;
    public AxisMotionParametersViewModel RelativeMotion { get; }
    public AxisMotionParametersViewModel AbsoluteMotion { get; }
    public AxisMotionParametersViewModel VelocityMotion { get; }
    public AxisHomeParametersViewModel HomeMotion { get; }
    public AxisMotionParametersViewModel ReciprocatingMotion { get; }
    private string _reciprocatingStart = "0";
    private string _reciprocatingEnd = "10";
    private string _reciprocatingCycles = "1";
    private string _reciprocatingTimeout = "30";
    private CancellationTokenSource? _reciprocationCancellation;
    private Task? _reciprocationTask;
    public string ReciprocatingStart
    {
        get => _reciprocatingStart;
        set => SetMotionInput(ref _reciprocatingStart, value, nameof(ReciprocatingStart));
    }
    public string ReciprocatingEnd
    {
        get => _reciprocatingEnd;
        set => SetMotionInput(ref _reciprocatingEnd, value, nameof(ReciprocatingEnd));
    }
    public string ReciprocatingCycles
    {
        get => _reciprocatingCycles;
        set => SetMotionInput(ref _reciprocatingCycles, value, nameof(ReciprocatingCycles));
    }
    public string ReciprocatingTimeout
    {
        get => _reciprocatingTimeout;
        set => SetMotionInput(ref _reciprocatingTimeout, value, nameof(ReciprocatingTimeout));
    }
    public string ReciprocatingValidationMessage =>
        !TryGetFiniteNumber(ReciprocatingStart, out var start) || !TryGetFiniteNumber(ReciprocatingEnd, out var end) || start == end
            ? "起点和终点必须是不同的有限数值。"
            : !int.TryParse(ReciprocatingCycles, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count <= 0
                ? "往复次数必须为正整数。"
                : !TryGetFiniteNumber(ReciprocatingTimeout, out var timeout) || timeout <= 0
                    ? "单段超时必须大于零。" : "";
    public int SelectedMotionTab
    {
        get => _selectedMotionTab;
        set
        {
            if (IsEditable) SetProperty(ref _selectedMotionTab, value);
        }
    }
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
        get => VelocityMotion.Velocity;
        set => VelocityMotion.Velocity = value;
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
    private string _commandPosition = "--";
    private bool? _enabled;
    private bool? _homeSignal;
    private bool? _positiveLimit;
    private bool? _negativeLimit;
    private bool? _axisAlarm;
    private bool? _driveAlarm;
    private string _axisAlarmCode = "--";
    private string _driveAlarmCode = "--";
    public string CommandPosition { get => _commandPosition; private set => SetProperty(ref _commandPosition, value); }
    public bool? Enabled { get => _enabled; private set => SetProperty(ref _enabled, value); }
    public bool? HomeSignal { get => _homeSignal; private set => SetProperty(ref _homeSignal, value); }
    public bool? PositiveLimit { get => _positiveLimit; private set => SetProperty(ref _positiveLimit, value); }
    public bool? NegativeLimit { get => _negativeLimit; private set => SetProperty(ref _negativeLimit, value); }
    public bool? AxisAlarm { get => _axisAlarm; private set => SetProperty(ref _axisAlarm, value); }
    public bool? DriveAlarm { get => _driveAlarm; private set => SetProperty(ref _driveAlarm, value); }
    public string AxisAlarmCode { get => _axisAlarmCode; private set => SetProperty(ref _axisAlarmCode, value); }
    public string DriveAlarmCode { get => _driveAlarmCode; private set => SetProperty(ref _driveAlarmCode, value); }
    public string EnabledText => StateText(Enabled, "已使能", "未使能");
    public string HomeSignalText => StateText(HomeSignal, "有效", "无效");
    public string PositiveLimitText => StateText(PositiveLimit, "触发", "未触发");
    public string NegativeLimitText => StateText(NegativeLimit, "触发", "未触发");
    public string AxisAlarmText => StateText(AxisAlarm, "报警", "正常");
    public string DriveAlarmText => StateText(DriveAlarm, "报警", "正常");
    private string _statusJson = "尚未读取当前轴状态。";
    public bool IsEditable => _owner.IsEditable;
    public bool IsConnected => _session.IsConnected;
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
    public AsyncRelayCommand SelectAxisCommand { get; }
    public AsyncRelayCommand RefreshAxisCommand { get; }
    public AsyncRelayCommand ReadAllAxesCommand { get; }
    public AsyncRelayCommand HomeCommand { get; }
    public AsyncRelayCommand MoveRelativeCommand { get; }
    public AsyncRelayCommand MoveAbsoluteCommand { get; }
    public AsyncRelayCommand MoveVelocityCommand { get; }
    public AsyncRelayCommand ReciprocateCommand { get; }
    public AsyncRelayCommand ReadPositionCommand { get; }
    public AsyncRelayCommand ReadStatusCommand { get; }
    public AsyncRelayCommand PowerOnCommand { get; }
    public AsyncRelayCommand PowerOffCommand { get; }
    public AsyncRelayCommand ClearAlarmCommand { get; }
    public AsyncRelayCommand StopCommand { get; }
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
    private async Task ExecuteReadAllAxes(object? parameter)
    {
        var selectedAxis = AxisIndex;
        AxisNumbers = Array.Empty<string>();
        _axisListLoaded = true;
        AxisIndex = string.Empty;
        AxisListMessage = "尚未取得轴列表，请读取所有轴。";
        await _owner.RunAsync("读取所有轴", ReadAllAxes, completed: result => UpdateAxisNumbers(result, selectedAxis));
        // 轴选择更新后，等列表读取结束再读取快照，避免嵌套任务被忙碌门槛拒绝。
        await RefreshAxisCommand.ExecuteAsync(null);
    }

    private string ReadAllAxes()
    {
        return _session.Execute("Axis.GetAxisList", "{}");
    }

    /// <summary>列表由控制器实际返回，保留稀疏轴号；空列表不补造轴 0。</summary>
    private void UpdateAxisNumbers(string result, string selectedAxis)
    {
        var axes = JsonSerializer.Deserialize<uint[]>(result) ?? throw new InvalidOperationException("控制器未返回有效轴列表。");
        if (axes.Any(axis => axis >= _session.AxisCapacity) || axes.Distinct().Count() != axes.Length)
        {
            throw new InvalidOperationException("控制器返回的轴列表包含越界或重复轴号。");
        }
        AxisNumbers = axes.Select(axis => axis.ToString(CultureInfo.InvariantCulture)).ToArray();
        // 回调发生在共享任务仍忙碌时，直接更新选择并显式通知，避免编辑门槛丢弃新轴号。
        // 再次进入页面仍保留有效的原选择，避免自动发现把操作目标悄悄切换到首轴。
        _axisIndex = AxisNumbers.Contains(selectedAxis) ? selectedAxis : AxisNumbers.FirstOrDefault() ?? string.Empty;
        OnPropertyChanged(nameof(AxisIndex));
        ClearReadResults();
        AxisListMessage = axes.Length == 0 ? "控制器未配置可用轴。" : $"已读取 {axes.Length} 个轴。";
    }

    /// <summary>每次进入时读取实际轴列表及所选轴快照，重复 Loaded 不重复提交。</summary>
    internal Task EnterPageAsync()
    {
        if (_pageActive) return _pageEntryTask;
        SetPageActive(true);
        return _pageEntryTask = ReadAllAxesCommand.ExecuteAsync(null);
    }

    /// <summary>页面卸载后暂停轮询，下次进入重新读取轴列表。</summary>
    internal void SetPageActive(bool active)
    {
        _pageActive = active;
        if (!active) _isMotionEditorFocused = false;
        UpdateAutomaticReadSchedule();
    }

    /// <summary>等待当前读取真正返回，期间不启动第二轮；异常在事件边界报告。</summary>
    private async void OnAutomaticReadTick(object? sender, EventArgs args)
    {
        try
        {
            await ReadAutomaticallyAsync();
        }
        catch (Exception error)
        {
            ClearReadResults();
            _owner.ReportError(error);
        }
    }

    /// <summary>轮询复用共享任务跟踪，忙碌或待确认时跳过；失败后清空旧快照，下一轮仅重试只读查询。</summary>
    internal async Task ReadAutomaticallyAsync()
    {
        if (!_pageActive || _automaticReadRunning || IsAxisDropDownOpen || IsVelocityDirectionDropDownOpen || _isMotionEditorFocused || !CanRefreshAxis(null)) return;
        _automaticReadRunning = true;
        _automaticReadTimer.Stop();
        try
        {
            var json = GetAxisParameters();
            await _owner.RunAsync(
                "自动读取轴位置及状态 " + json,
                () => ReadAxisSnapshot(json),
                completed: UpdateAxisSnapshot,
                reportStatus: false,
                failed: ClearReadResults);
        }
        finally
        {
            _automaticReadRunning = false;
            UpdateAutomaticReadSchedule();
        }
    }

    /// <summary>只有页面可见、已连接且目标有效时计时；命令忙碌和确认期间暂停。</summary>
    private void UpdateAutomaticReadSchedule()
    {
        // 展开列表时暂停轮询，避免自动读取的忙碌门控禁用 ComboBox 并关闭弹层。
        if (_pageActive && !_automaticReadRunning && !IsAxisDropDownOpen && !IsVelocityDirectionDropDownOpen && !_isMotionEditorFocused && CanRefreshAxis(null))
        {
            _automaticReadTimer.Start();
        }
        else
        {
            _automaticReadTimer.Stop();
        }
    }

    /// <summary>成功关闭后解除计时事件，进行中的读取已由主窗口等待完成。</summary>
    internal void StopAutomaticReading()
    {
        _pageActive = false;
        _automaticReadTimer.Stop();
        _automaticReadTimer.Tick -= OnAutomaticReadTick;
    }

    private bool CanSelectAxis(object? parameter)
    {
        return IsEditable && IsConnected && parameter is string axis && AxisNumbers.Contains(axis);
    }

    /// <summary>视图仅转发选择事件；请求轴号和后台读取仍由模型固定并交给共享任务边界。</summary>
    private Task ExecuteSelectAxis(object? parameter)
    {
        AxisIndex = (string)parameter!;
        return ExecuteRefreshAxis(null);
    }

    private bool CanRefreshAxis(object? parameter)
    {
        return CanUseAxisCommand("Axis.ReadAxisCommandPosition")
            && CanUseAxisCommand("Axis.ReadAxisActualPosition")
            && CanUseAxisCommand("Axis.ReadAxisStatusBase");
    }

    /// <summary>切换后先清空整组快照，读取期间禁止变更目标；停止仍沿用可排队入口。</summary>
    private Task ExecuteRefreshAxis(object? parameter)
    {
        var json = GetAxisParameters();
        ClearReadResults();
        return _owner.RunAsync("读取轴位置及状态 " + json, () => ReadAxisSnapshot(json), completed: UpdateAxisSnapshot);
    }

    /// <summary>同一轴的规划位置、实际位置、基本状态顺序读取，不并行读取或改变设备状态。</summary>
    private string ReadAxisSnapshot(string json)
    {
        var commandPosition = JsonSerializer.Deserialize<double>(_session.Execute("Axis.ReadAxisCommandPosition", json));
        var actualPosition = JsonSerializer.Deserialize<double>(_session.Execute("Axis.ReadAxisActualPosition", json));
        var status = JsonSerializer.Deserialize<JsonElement>(_session.Execute("Axis.ReadAxisStatusBase", json));
        if (!double.IsFinite(commandPosition) || !double.IsFinite(actualPosition) || status.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("控制器返回的位置或状态无效。");
        }
        return JsonSerializer.Serialize(new { commandPosition, actualPosition, status });
    }

    private void UpdateAxisSnapshot(string result)
    {
        using var document = JsonDocument.Parse(result);
        var snapshot = document.RootElement;
        CommandPosition = snapshot.GetProperty("commandPosition").GetDouble().ToString("F3", CultureInfo.InvariantCulture);
        CurrentPosition = snapshot.GetProperty("actualPosition").GetDouble().ToString("F3", CultureInfo.InvariantCulture);
        UpdateStatus(snapshot.GetProperty("status").GetRawText());
    }

    private static string StateText(bool? state, string active, string inactive)
    {
        return state.HasValue ? state.Value ? active : inactive : "未知";
    }

    /// <summary>SDK 枚举支持字符串或数值编码，缺失和未定义状态均保留未知，不默认视为 OFF。</summary>
    private static bool? ReadSignal(JsonElement status, string name)
    {
        if (!status.TryGetProperty(name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() switch { "YKE_TRUE" => true, "YKE_FALSE" => false, _ => null };
        }
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number switch { 1 => true, 0 => false, _ => null };
        return null;
    }

    private static string ReadAlarmCode(JsonElement status, string name)
    {
        if (!status.TryGetProperty(name, out var value)) return "--";
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "--" : value.GetRawText();
    }

    private void NotifyStatusTexts()
    {
        OnPropertyChanged(nameof(EnabledText));
        OnPropertyChanged(nameof(HomeSignalText));
        OnPropertyChanged(nameof(PositiveLimitText));
        OnPropertyChanged(nameof(NegativeLimitText));
        OnPropertyChanged(nameof(AxisAlarmText));
        OnPropertyChanged(nameof(DriveAlarmText));
    }

    private bool CanHome(object? parameter)
    {
        return CanUseAxisCommand("Axis.StartHome") && CanUseAxisCommand("Axis.GetHomeConfig") && HomeMotion.IsValid;
    }

    private bool CanMoveRelative(object? parameter)
    {
        return CanUseAxisCommand("Axis.MoveRelativeEx") && TryGetFiniteNumber(RelativeDistance, out _) && RelativeMotion.IsValid;
    }

    private bool CanMoveAbsolute(object? parameter)
    {
        return CanUseAxisCommand("Axis.MoveAbsoluteEx") && TryGetFiniteNumber(AbsolutePosition, out _) && AbsoluteMotion.IsValid;
    }

    private bool CanMoveVelocity(object? parameter)
    {
        return CanUseAxisCommand("Axis.MoveVelocityEx") && VelocityMotion.IsValid && TryGetFiniteNumber(Velocity, out var speed)
            && speed > 0 && VelocityDirections.Contains(VelocityDirection);
    }

    /// <summary>先读取该轴已有回零配置，再固定轴号和配置直接启动回零；读取失败不启动运动。</summary>
    private async Task ExecuteHome(object? parameter)
    {
        var axis = GetAxis();
        _homeConfigJson = null;
        await ReadAxisValue("Axis.GetHomeConfig", StoreHomeConfig);
        if (_homeConfigJson is null) return;
        var config = JsonNode.Parse(_homeConfigJson)!.AsObject();
        HomeMotion.ApplyTo(config);
        var json = JsonSerializer.Serialize(new { axisIndex = axis, config });
        await _owner.RequestDiagnosticCommand("Axis.StartHome", json, requireConfirmation: false);
    }

    private void StoreHomeConfig(string result)
    {
        _homeConfigJson = result;
    }

    /// <summary>相对和绝对运动使用各自选项卡的速度草稿，随当前指令传入，不改写默认参数。</summary>
    private Task ExecuteMoveRelative(object? parameter)
    {
        if (!TryGetFiniteNumber(RelativeDistance, out var distance)) throw new ArgumentException(DistanceValidationMessage);
        return RequestProfileMotion("Axis.MoveRelativeEx", "distance", distance, RelativeMotion);
    }

    private Task ExecuteMoveAbsolute(object? parameter)
    {
        if (!TryGetFiniteNumber(AbsolutePosition, out var position)) throw new ArgumentException(PositionValidationMessage);
        return RequestProfileMotion("Axis.MoveAbsoluteEx", "position", position, AbsoluteMotion);
    }

    /// <summary>速度保持正值，方向单独编码，执行前固定完整请求。</summary>
    private Task ExecuteMoveVelocity(object? parameter)
    {
        if (!TryGetFiniteNumber(Velocity, out var velocity) || velocity <= 0 || !VelocityDirections.Contains(VelocityDirection))
        {
            throw new ArgumentException("请输入有效运行速度并选择运动方向。");
        }
        var direction = VelocityDirection == "正向" ? "YKE_DIRECTION_POSITIVE" : "YKE_DIRECTION_NEGATIVE";
        var request = CreateMotionRequest("Axis.MoveVelocityEx");
        var config = request["config"]!.AsObject();
        config["direction"] = direction;
        VelocityMotion.ApplyTo(config["motion"]!.AsObject());
        return _owner.RequestDiagnosticCommand("Axis.MoveVelocityEx", request.ToJsonString(), requireConfirmation: false);
    }

    private bool CanEditMotionParameters()
    {
        return IsEditable;
    }

    private void OnMotionParametersChanged()
    {
        OnPropertyChanged(nameof(Velocity));
        RefreshMotionCommands();
    }

    /// <summary>参数输入期间暂停周期读取，避免忙碌门控中断键盘输入；离开输入框后恢复。</summary>
    internal void SetMotionEditorFocused(bool focused)
    {
        _isMotionEditorFocused = focused;
        UpdateAutomaticReadSchedule();
    }

    /// <summary>复用 Hardware 提供的完整结构模板，保留定长数组和当前 SDK 需要的字段。</summary>
    private JsonObject CreateMotionRequest(string key)
    {
        var command = _session.Commands.Single(item => item.Key == key);
        var request = JsonNode.Parse(command.ParameterTemplate)!.AsObject();
        request["axisIndex"] = GetAxis();
        return request;
    }

    private Task RequestProfileMotion(string key, string coordinateName, double coordinate, AxisMotionParametersViewModel parameters)
    {
        var request = CreateMotionRequest(key);
        var config = request["config"]!.AsObject();
        config[coordinateName] = coordinate;
        parameters.ApplyTo(config["motion"]!.AsObject());
        return _owner.RequestDiagnosticCommand(key, request.ToJsonString(), requireConfirmation: false);
    }

    private bool CanReciprocate(object? parameter)
    {
        return CanUseAxisCommand("Axis.MoveAbsoluteEx") && CanRefreshAxis(null)
            && ReciprocatingMotion.IsValid && ReciprocatingValidationMessage.Length == 0;
    }

    /// <summary>执行前固定轴号、两个绝对位置和速度；运行中不再读取可变输入。</summary>
    private Task ExecuteReciprocate(object? parameter)
    {
        var start = CreateMotionRequest("Axis.MoveAbsoluteEx");
        var end = CreateMotionRequest("Axis.MoveAbsoluteEx");
        start["config"]!["position"] = double.Parse(ReciprocatingStart, CultureInfo.InvariantCulture);
        end["config"]!["position"] = double.Parse(ReciprocatingEnd, CultureInfo.InvariantCulture);
        ReciprocatingMotion.ApplyTo(start["config"]!["motion"]!.AsObject());
        ReciprocatingMotion.ApplyTo(end["config"]!["motion"]!.AsObject());
        var request = new AxisReciprocationRequest(GetAxis(), start.ToJsonString(), end.ToJsonString(),
            int.Parse(ReciprocatingCycles, CultureInfo.InvariantCulture), double.Parse(ReciprocatingTimeout, CultureInfo.InvariantCulture));
        _session.Commands.Single(command => command.Key == "Axis.MoveAbsoluteEx").ValidateParameters(request.StartJson);
        _session.Commands.Single(command => command.Key == "Axis.MoveAbsoluteEx").ValidateParameters(request.EndJson);
        return RunReciprocationAsync(request);
    }

    /// <summary>沿用主窗口的后台任务和关闭等待；取消后等待停止指令真实返回才恢复编辑。</summary>
    private async Task RunReciprocationAsync(AxisReciprocationRequest request)
    {
        using var cancellation = new CancellationTokenSource();
        _reciprocationCancellation = cancellation;
        var progress = new Progress<string>(UpdateReciprocationSnapshot);
        try
        {
            _reciprocationTask = _owner.RunAsync("往复运动 轴 " + request.Axis,
                () => AxisReciprocation.Run(_session, request, cancellation.Token, progress), failed: ClearReadResults);
            await _reciprocationTask;
        }
        finally
        {
            _reciprocationCancellation = null;
            _reciprocationTask = null;
        }
    }

    /// <summary>关闭和停止仅发出取消信号；硬件循环负责停止并禁止后续运动。</summary>
    internal void CancelReciprocation()
    {
        _reciprocationCancellation?.Cancel();
    }

    /// <summary>运行中的回读由硬件循环产生，界面线程更新；结束后的排队回调不覆盖新状态。</summary>
    private void UpdateReciprocationSnapshot(string snapshot)
    {
        if (_reciprocationCancellation is { IsCancellationRequested: false } && !_owner.IsClosing)
            UpdateAxisSnapshot(snapshot);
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
        ReciprocateCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(ReciprocatingValidationMessage));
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

    /// <summary>固定当前轴号为 JSON 参数，后台执行不再读取可变输入。</summary>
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
        ClearStatusResults();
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
        CurrentPosition = JsonSerializer.Deserialize<double>(result).ToString("F3", CultureInfo.InvariantCulture);
    }

    /// <summary>原点和限位读取基本状态中的信号，报警按厂商 warnning 位 0/位 1 分开显示。</summary>
    private void UpdateStatus(string result)
    {
        using var document = JsonDocument.Parse(result);
        var status = document.RootElement;
        if (status.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("控制器返回的轴状态无效。");
        Enabled = ReadSignal(status, "power_on");
        HomeSignal = ReadSignal(status, "home_switch");
        PositiveLimit = ReadSignal(status, "limit_switch_pos");
        NegativeLimit = ReadSignal(status, "limit_switch_neg");
        var hasWarning = status.TryGetProperty("warnning", out var warningValue) && warningValue.ValueKind == JsonValueKind.Number && warningValue.TryGetUInt32(out _);
        var warnings = hasWarning ? warningValue.GetUInt32() : 0;
        AxisAlarm = hasWarning ? (warnings & 1u) != 0 : null;
        DriveAlarm = hasWarning ? (warnings & 2u) != 0 : null;
        AxisAlarmCode = ReadAlarmCode(status, "axis_warn_id");
        DriveAlarmCode = ReadAlarmCode(status, "drv_error_id");
        StatusJson = result;
        NotifyStatusTexts();
    }

    /// <summary>使能通过共享入口直接执行，仍保留连接、忙碌和目标轴校验。</summary>
    private Task ExecutePowerOn(object? parameter)
    {
        return _owner.RequestDiagnosticCommand("Axis.PowerOn", GetAxisParameters(), requireConfirmation: false);
    }

    /// <summary>去使能按既有指令规则直接下发，结果进入底栏状态。</summary>
    private Task ExecutePowerOff(object? parameter)
    {
        return _owner.RequestDiagnosticCommand("Axis.PowerOff", GetAxisParameters(), requireConfirmation: false);
    }

    /// <summary>清报警通过共享入口直接执行，错误和返回结果沿用统一反馈。</summary>
    private Task ExecuteClearAlarm(object? parameter)
    {
        return _owner.RequestDiagnosticCommand("Axis.ClearAxisWarn", GetAxisParameters(), requireConfirmation: false);
    }

    /// <summary>固定轴号后提交停止请求，不改变其他页面的操作目标。</summary>
    private Task ExecuteStop(object? parameter)
    {
        if (_reciprocationCancellation is not null)
        {
            CancelReciprocation();
            return _reciprocationTask ?? Task.CompletedTask;
        }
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
        CommandPosition = "--";
        ClearStatusResults();
    }

    /// <summary>失效和读取失败均使用未知状态，不沿用旧报警或将未知视为正常。</summary>
    private void ClearStatusResults()
    {
        Enabled = HomeSignal = PositiveLimit = NegativeLimit = AxisAlarm = DriveAlarm = null;
        AxisAlarmCode = DriveAlarmCode = "--";
        StatusJson = "尚未读取当前轴状态。";
        NotifyStatusTexts();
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
        SelectAxisCommand.RaiseCanExecuteChanged();
        RefreshAxisCommand.RaiseCanExecuteChanged();
        ReadAllAxesCommand.RaiseCanExecuteChanged();
        RefreshMotionCommands();
        RelativeMotion.RefreshEditableState();
        AbsoluteMotion.RefreshEditableState();
        VelocityMotion.RefreshEditableState();
        HomeMotion.RefreshEditableState();
        ReciprocatingMotion.RefreshEditableState();
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(AxisValidationMessage));
        ReadPositionCommand.RaiseCanExecuteChanged();
        ReadStatusCommand.RaiseCanExecuteChanged();
        PowerOnCommand.RaiseCanExecuteChanged();
        PowerOffCommand.RaiseCanExecuteChanged();
        ClearAlarmCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        UpdateAutomaticReadSchedule();
    }
    #endregion
}
