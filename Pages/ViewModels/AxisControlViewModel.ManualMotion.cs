using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using BasicConfig.Models;
using Common.Mvvm;
using Hardware.Models;
using Language.Services;
using Motion.Models;
using RunTimeData.Models;

namespace Pages.ViewModels;

public sealed partial class AxisControlViewModel
{
    #region 属性
    private static readonly TimeSpan ReadbackInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan MotionPollInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(3);
    private const decimal PositionTolerance = 0.01m;
    private readonly DispatcherTimer _readbackTimer = new() { Interval = ReadbackInterval };
    private Task _readbackTask = Task.CompletedTask;
    private CancellationTokenSource? _manualCancellation;
    private bool _isManualRunActive, _isJogRun, _isActive, _manualDisposed;
    private string? _draftIdentity;
    private string _speedSourcePath = string.Empty;
    private string? _speedSourceText, _speedNamedText, _speedAxisText;
    private string _parameterSaveMessage = string.Empty;
    private string _reciprocatingStart = "0", _reciprocatingEnd = "10", _reciprocatingCycles = "1", _segmentTimeout = "30";
    public AxisMotionTabViewModel HomeMotion { get; } = new("Home");
    public AxisMotionTabViewModel RelativeMotion { get; } = new("Relative");
    public AxisMotionTabViewModel AbsoluteMotion { get; } = new("Absolute");
    public AxisMotionTabViewModel JogMotion { get; } = new("Jog");
    public AxisMotionTabViewModel ReciprocatingMotion { get; } = new("Reciprocating");
    private IEnumerable<AxisMotionTabViewModel> ManualTabs => [HomeMotion, RelativeMotion, AbsoluteMotion, JogMotion, ReciprocatingMotion];
    public Task ManualMotionTask { get; private set; } = Task.CompletedTask;
    public bool IsManualRunActive => _isManualRunActive;
    public bool CanSelectAxis => !Session.IsBusy && !IsManualRunActive;
    private bool HasManualParameters => _draftIdentity is not null;
    public bool CanEditParameters => CanSelectAxis && HasSelectedAxis && HasManualParameters && Session.HasAccess(Permission);
    public string ParameterSaveMessage { get => _parameterSaveMessage; private set => SetProperty(ref _parameterSaveMessage, value); }
    // Jog 按压期间不能随会话忙碌禁用自身按钮，否则鼠标捕获丢失会导致刚启动就停止。
    public bool CanJog => Session.HasAccess(Permission) && (IsManualRunActive ? _isJogRun : CanExecuteMove(null) && HasManualParameters);
    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            if (value && !_manualDisposed) _readbackTimer.Start();
            else
            {
                _readbackTimer.Stop();
                CancelManualMotion();
            }
        }
    }
    public string ReciprocatingStart { get => _reciprocatingStart; set => SetProperty(ref _reciprocatingStart, value); }
    public string ReciprocatingEnd { get => _reciprocatingEnd; set => SetProperty(ref _reciprocatingEnd, value); }
    public string ReciprocatingCycles { get => _reciprocatingCycles; set => SetProperty(ref _reciprocatingCycles, value); }
    public string SegmentTimeout { get => _segmentTimeout; set => SetProperty(ref _segmentTimeout, value); }
    #endregion

    #region 命令
    public AsyncRelayCommand ClearAlarmCommand { get; }
    public RelayCommand StartJogCommand { get; }
    public RelayCommand StopJogCommand { get; }
    public AsyncRelayCommand ReciprocateCommand { get; }
    public RelayCommand SaveSpeedParametersCommand { get; }
    #endregion

    #region 方法
    private void InitializeManualReadback()
    {
        ClearManualDrafts();
        _readbackTimer.Tick += OnReadbackTick;
    }

    private bool CanHomeWithParameters(object? parameter) => CanExecuteMove(parameter) && HasManualParameters;
    private bool CanRelativeWithParameters(object? parameter) => CanExecuteMove(parameter) && HasManualParameters;
    private bool CanAbsoluteWithParameters(object? parameter) => CanExecuteMove(parameter) && HasManualParameters;

    /// <summary>保留各模式的字段结构，无目标或文件损坏时显示禁用的空输入，避免整个参数区消失。</summary>
    private void ClearManualDrafts()
    {
        _draftIdentity = null;
        ParameterSaveMessage = string.Empty;
        foreach (var tab in ManualTabs) tab.Parameters.Clear();
        PopulateManualDrafts(new AxisSpeedConfiguration());
        if (SelectedConfiguredAxis is null) SpeedConfigurationMessage = LanguageManager.GetString("Motion_SelectAxisParameters");
    }

    /// <summary>首次选轴从配置填充草稿；回读重建同一轴及语言切换不能覆盖正在编辑的输入。</summary>
    private void SynchronizeManualDrafts(AxisSpeedConfiguration speed)
    {
        var axis = SelectedConfiguredAxis!.Configuration;
        var identity = $"{axis.ControllerId}|{axis.AxisNo}|{axis.AxisName}";
        if (_draftIdentity == identity)
        {
            foreach (var field in ManualTabs.SelectMany(tab => tab.Parameters)) field.RefreshTitle();
            return;
        }
        ClearManualDrafts();
        foreach (var tab in ManualTabs) tab.Parameters.Clear();
        PopulateManualDrafts(speed);
        _draftIdentity = identity;
    }

    /// <summary>新模式独立加载；旧文件只有单项 Jog 时沿用原兼容来源，不在浏览时改写文件。</summary>
    private void PopulateManualDrafts(AxisSpeedConfiguration speed)
    {
        AddParameter(HomeMotion, "Mode", "Motion_HomeMode", speed.Home.Mode);
        AddParameter(HomeMotion, "SearchVelocity", "Motion_HomeSearchVelocity", speed.Home.SearchVelocity);
        AddParameter(HomeMotion, "CrawlVelocity", "Motion_HomeCrawlVelocity", speed.Home.CrawlVelocity);
        AddParameter(HomeMotion, "Acceleration", "Motion_SpeedAcceleration", speed.Home.Acceleration);
        AddParameter(HomeMotion, "Jerk", "Motion_HomeJerk", speed.Home.Jerk);
        AddParameter(HomeMotion, "Offset", "Motion_HomeOffset", speed.Home.Offset);
        AddParameter(HomeMotion, "ClearPositionAfterHome", "Motion_HomeClearPosition", speed.Home.ClearPositionAfterHome, true);
        AddMotionParameters(RelativeMotion, speed.Relative);
        AddMotionParameters(AbsoluteMotion, speed.Absolute);
        AddMotionParameters(ReciprocatingMotion, speed.Reciprocating ?? speed.Absolute);
        AddMotionParameters(JogMotion, speed.Jog ?? speed.Velocity);
        if (speed.Jog is null)
            JogMotion.Parameters.Single(parameter => parameter.Key == "Velocity").Value = speed.JogVelocity?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
    }

    private static void AddParameter(AxisMotionTabViewModel tab, string key, string title, object? value, bool boolean = false)
        => tab.Parameters.Add(new AxisMotionParameterViewModel(key, title, value, boolean));

    private static void AddMotionParameters(AxisMotionTabViewModel tab, AxisMotionConfiguration speed)
    {
        AddParameter(tab, "Velocity", "Motion_SpeedRun", speed.Velocity);
        AddParameter(tab, "StartVelocity", "Motion_SpeedStart", speed.StartVelocity);
        AddParameter(tab, "StopVelocity", "Motion_SpeedStop", speed.StopVelocity);
        AddParameter(tab, "Acceleration", "Motion_SpeedAcceleration", speed.Acceleration);
        AddParameter(tab, "Deceleration", "Motion_SpeedDeceleration", speed.Deceleration);
        AddParameter(tab, "AccelerationJerk", "Motion_SpeedAccelerationJerk", speed.AccelerationJerk);
        AddParameter(tab, "DecelerationJerk", "Motion_SpeedDecelerationJerk", speed.DecelerationJerk);
    }

    private static AxisMotionParameters CaptureMotionParameters(AxisMotionTabViewModel tab)
    {
        var motion = new AxisMotionParameters
        {
            Velocity = tab.Number("Velocity"),
            StartVelocity = tab.Number("StartVelocity"),
            StopVelocity = tab.Number("StopVelocity"),
            Acceleration = tab.Number("Acceleration"),
            Deceleration = tab.Number("Deceleration"),
            AccelerationJerk = tab.Number("AccelerationJerk"),
            DecelerationJerk = tab.Number("DecelerationJerk")
        };
        motion.Validate();
        return motion;
    }

    private AxisManualMotionRequest CaptureRequest(AxisManualMotionMode mode, AxisMotionTabViewModel tab, string coordinate = "0", bool negative = false)
    {
        if (SelectedAxis is null || !HasManualParameters) throw new ArgumentException("轴速度参数不可用。");
        var id = SelectedAxis!.AxisId;
        if (mode != AxisManualMotionMode.Home)
        {
            var value = ParseNumber(coordinate);
            return new(id, mode, value, negative, CaptureMotionParameters(tab));
        }
        return new(id, mode, Home: CaptureHomeParameters(tab));
    }

    /// <summary>回原与保存复用同一校验；本地参数编辑不要求连接控制器。</summary>
    private static AxisHomeParameters CaptureHomeParameters(AxisMotionTabViewModel tab)
    {
        var modeValue = tab.Number("Mode");
        if (modeValue.HasValue && (modeValue != decimal.Truncate(modeValue.Value) || modeValue < int.MinValue || modeValue > int.MaxValue))
            throw new ArgumentException(LanguageManager.GetString("Motion_HomeMode") + "：" + LanguageManager.GetString("Motion_InvalidNumbers"));
        var home = new AxisHomeParameters
        {
            Mode = modeValue.HasValue ? (int)modeValue : null,
            SearchVelocity = tab.Number("SearchVelocity"), CrawlVelocity = tab.Number("CrawlVelocity"),
            Acceleration = tab.Number("Acceleration"), Jerk = tab.Number("Jerk"), Offset = tab.Number("Offset"),
            ClearPositionAfterHome = tab.Flag("ClearPositionAfterHome")
        };
        home.Validate();
        return home;
    }

    private static decimal ParseNumber(string input)
    {
        if (!decimal.TryParse(input, NumberStyles.Float, CultureInfo.CurrentCulture, out var value))
            throw new ArgumentException(LanguageManager.GetString("Motion_InvalidNumbers"));
        return value;
    }

    /// <summary>保存仅处理当前选项卡，不要求设备在线，也不下发任何控制器指令。</summary>
    private bool CanSaveSpeedParameters(object? parameter) => CanEditParameters && SelectedAxis?.IsMoving != true
        && ManualTabs.Any(tab => tab.Key == parameter as string);

    private static string? ReadSpeedFileText(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

    /// <summary>保留读取时的命名文件、兼容来源及轴清单快照，防止覆盖 Tool 或外部程序的新配置。</summary>
    private void CaptureSpeedFileSnapshot()
    {
        var axis = SelectedConfiguredAxis!.Configuration;
        _speedNamedText = ReadSpeedFileText(SpeedConfigPath);
        var legacy = Path.Combine(_speeds.DirectoryPath, "Axis" + axis.AxisNo.ToString(CultureInfo.InvariantCulture) + "Speed.json");
        _speedSourcePath = _speedNamedText is null && File.Exists(legacy) ? legacy : SpeedConfigPath;
        _speedSourceText = ReadSpeedFileText(_speedSourcePath);
        _speedAxisText = File.ReadAllText(_configuration.ConfigPath);
    }

    /// <summary>读前记录来源、读后复核，避免把加载途中被外部替换的文件当成本次草稿基线。</summary>
    private AxisSpeedConfiguration ReadManualSpeedConfiguration(AxisConfiguration axis)
    {
        var isNewAxis = _draftIdentity != $"{axis.ControllerId}|{axis.AxisNo}|{axis.AxisName}";
        if (isNewAxis) CaptureSpeedFileSnapshot();
        var speed = _speeds.Load(axis, readOnly: true);
        if (isNewAxis) EnsureSpeedFileUnchanged();
        return speed;
    }

    private void EnsureSpeedFileUnchanged()
    {
        if (_speedNamedText != ReadSpeedFileText(SpeedConfigPath) || _speedSourceText != ReadSpeedFileText(_speedSourcePath)
            || _speedAxisText != ReadSpeedFileText(_configuration.ConfigPath))
            throw new IOException(LanguageManager.GetString("Motion_SpeedFileChanged"));
    }

    /// <summary>校验当前组后合并到完整文件；其他组和未保存草稿独立保留，损坏或过期文件拒绝覆盖。</summary>
    private void ExecuteSaveSpeedParameters(object? parameter)
    {
        if (!CanSaveSpeedParameters(parameter)) return;
        var tab = ManualTabs.Single(item => item.Key == (string)parameter!);
        var axis = SelectedConfiguredAxis!.Configuration;
        var sequence = ++_operationSequence;
        var operation = LanguageManager.GetString("Motion_SaveSpeedParameters");
        AppendLog(sequence, axis.AxisName, operation, "Motion_LogRequest", tab.Key);
        try
        {
            EnsureSpeedFileUnchanged();
            var candidate = _speeds.Load(axis, readOnly: true);
            switch (tab.Key)
            {
                case "Home":
                    var home = CaptureHomeParameters(tab);
                    candidate.Home = new AxisHomeConfiguration
                    {
                        Mode = home.Mode, SearchVelocity = home.SearchVelocity, CrawlVelocity = home.CrawlVelocity,
                        Acceleration = home.Acceleration, Jerk = home.Jerk, Offset = home.Offset,
                        ClearPositionAfterHome = home.ClearPositionAfterHome
                    };
                    break;
                case "Relative": candidate.Relative = CaptureMotionConfiguration<AxisRelativeMotionConfiguration>(tab); break;
                case "Absolute": candidate.Absolute = CaptureMotionConfiguration<AxisMotionConfiguration>(tab); break;
                case "Jog":
                    candidate.Jog = CaptureMotionConfiguration<AxisMotionConfiguration>(tab);
                    candidate.JogVelocity = candidate.Jog.Velocity;
                    break;
                case "Reciprocating": candidate.Reciprocating = CaptureMotionConfiguration<AxisMotionConfiguration>(tab); break;
            }
            EnsureSpeedFileUnchanged();
            _speeds.Save(candidate);
            CaptureSpeedFileSnapshot();
            LoadSpeedParameters();
            ParameterSaveMessage = LanguageManager.GetString("Motion_SpeedParametersSaved") + SpeedConfigPath;
            AppendLog(sequence, axis.AxisName, operation, "Motion_LogSuccess", SpeedConfigPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            ParameterSaveMessage = LanguageManager.GetString("Motion_SpeedParametersSaveFailed") + error.Message;
            AppendLog(sequence, axis.AxisName, operation, "Motion_LogException", error.Message);
            Session.ReportError(error);
        }
        RefreshAccess();
    }

    /// <summary>保存与运动复用七项曲线校验，不把目标位置、往复次数或超时写入速度文件。</summary>
    private static T CaptureMotionConfiguration<T>(AxisMotionTabViewModel tab) where T : AxisMotionConfiguration, new()
    {
        var motion = CaptureMotionParameters(tab);
        return new T
        {
            Velocity = motion.Velocity, StartVelocity = motion.StartVelocity, StopVelocity = motion.StopVelocity,
            Acceleration = motion.Acceleration, Deceleration = motion.Deceleration,
            AccelerationJerk = motion.AccelerationJerk, DecelerationJerk = motion.DecelerationJerk
        };
    }

    private Task ExecuteProfileMotionAsync(AxisManualMotionMode mode, AxisMotionTabViewModel tab, string key, string coordinate = "0")
    {
        try
        {
            var request = CaptureRequest(mode, tab, coordinate);
            return Session.ExecuteAsync(Permission, ExecuteCapturedAsync);
            Task<MotionOperationResult> ExecuteCapturedAsync(CancellationToken token) =>
                RecordOperationAsync(key, ExecuteRequestAsync, GetCapturedInputs, true, token, request.AxisId);
            Task<MotionOperationResult> ExecuteRequestAsync(CancellationToken token) => Session.Manager.ExecuteAxisMotionAsync(request, token);
            string GetCapturedInputs() => JsonSerializer.Serialize(request);
        }
        catch (ArgumentException error)
        {
            ReportManualInputError(key, error);
            return Task.CompletedTask;
        }
    }

    private void ReportManualInputError(string key, Exception error)
    {
        var number = ++_operationSequence;
        var axis = SelectedAxis?.AxisId ?? "-";
        var operation = LanguageManager.GetString(key);
        AppendLog(number, axis, operation, "Motion_LogRequest", JsonSerializer.Serialize(new { TargetPosition, RelativeDistance, ReciprocatingStart, ReciprocatingEnd }));
        AppendLog(number, axis, operation, "Motion_LogRejected", error.Message);
        LogFeedback = error.Message;
        Session.SetStatus("Motion_InvalidNumbers");
    }

    private bool CanClearAlarm(object? parameter) => Session.NormalAvailable(Permission) && CanAxis && !SelectedAxis!.IsMoving;
    private Task ExecuteClearAlarmAsync(object? parameter) => ExecuteOperationAsync("Motion_ClearAxisAlarm", ClearAxisAlarmAsync);
    private Task<MotionOperationResult> ClearAxisAlarmAsync(CancellationToken token) => Session.Manager.ClearAxisAlarmAsync(SelectedAxis!.AxisId, token);
    private bool CanStartJog(object? parameter) => CanJog;
    /// <summary>按压入口保持启用，长任务保存到 ManualMotionTask 并由会话跟踪，松开及退出可等待实际停止。</summary>
    private void ExecuteStartJog(object? parameter)
    {
        if (IsManualRunActive || !CanExecuteMove(null)) return;
        try
        {
            var request = CaptureRequest(AxisManualMotionMode.Jog, JogMotion, negative: parameter?.ToString() == "Negative");
            ManualMotionTask = RunManualMotionAsync(request, null);
        }
        catch (ArgumentException error)
        {
            ReportManualInputError("Motion_Jog", error);
        }
    }
    private void ExecuteStopJog(object? parameter)
    {
        if (_isJogRun) CancelManualMotion();
    }
    private bool CanReciprocate(object? parameter) => CanExecuteMove(null) && HasManualParameters && SelectedAxis?.IsMotionDone.HasValue == true;

    private Task ExecuteReciprocateAsync(object? parameter)
    {
        try
        {
            var start = ParseNumber(ReciprocatingStart);
            var end = ParseNumber(ReciprocatingEnd);
            if (start == end || !int.TryParse(ReciprocatingCycles, out var cycles) || cycles <= 0)
                throw new ArgumentException(LanguageManager.GetString("Motion_ReciprocatingInvalid"));
            var seconds = ParseNumber(SegmentTimeout);
            if (seconds <= 0 || seconds > TimeSpan.MaxValue.Ticks / (decimal)TimeSpan.TicksPerSecond)
                throw new ArgumentException(LanguageManager.GetString("Motion_ReciprocatingInvalid"));
            var request = CaptureRequest(AxisManualMotionMode.Absolute, ReciprocatingMotion, ReciprocatingStart);
            ManualMotionTask = RunManualMotionAsync(request, new ReciprocationSettings(start, end, cycles, TimeSpan.FromTicks(decimal.ToInt64(seconds * TimeSpan.TicksPerSecond))));
            return ManualMotionTask;
        }
        catch (ArgumentException error)
        {
            ReportManualInputError("Motion_Reciprocating", error);
            return Task.CompletedTask;
        }
    }

    private sealed record ReciprocationSettings(decimal Start, decimal End, int Cycles, TimeSpan Timeout);

    /// <summary>长动作纳入现有会话的忙碌、取消及退出等待，停止始终针对启动时固定的轴。</summary>
    private async Task RunManualMotionAsync(AxisManualMotionRequest request, ReciprocationSettings? reciprocation)
    {
        _isManualRunActive = true;
        _isJogRun = reciprocation is null;
        NotifyManualRun();
        try
        {
            await Session.ExecuteAsync(Permission, RunCapturedAsync);
        }
        finally
        {
            _manualCancellation?.Dispose();
            _manualCancellation = null;
            _isManualRunActive = false;
            _isJogRun = false;
            NotifyManualRun();
        }

        async Task<MotionOperationResult> RunCapturedAsync(CancellationToken lifetime)
        {
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            _manualCancellation = cancellation;
            var issued = false;
            var completed = false;
            Exception? failure = null;
            try
            {
                if (reciprocation is null)
                {
                    await IssueAsync(request, cancellation.Token);
                    while (true)
                    {
                        await Task.Delay(MotionPollInterval, cancellation.Token);
                        await Session.Manager.RefreshRuntimeDataAsync(cancellation.Token);
                        EnsureOwnedAxisReady(request.AxisId);
                    }
                }
                await MoveAndWaitAsync(reciprocation.Start, cancellation.Token);
                for (var cycle = 0; cycle < reciprocation.Cycles; cycle++)
                {
                    await MoveAndWaitAsync(reciprocation.End, cancellation.Token);
                    await MoveAndWaitAsync(reciprocation.Start, cancellation.Token);
                }
                completed = true;
                AppendLog(++_operationSequence, request.AxisId, LanguageManager.GetString("Motion_Reciprocating"), "Motion_LogSuccess",
                    $"{reciprocation.Cycles} · {LanguageManager.GetString("Motion_ReciprocatingCompleted")}");
                return MotionOperationResult.Ok(LanguageManager.GetString("Motion_ReciprocatingCompleted"), request.AxisId);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                AppendLog(++_operationSequence, request.AxisId, LanguageManager.GetString(reciprocation is null ? "Motion_Jog" : "Motion_Reciprocating"),
                    "Motion_LogCancelled", LanguageManager.GetString("Motion_ManualStopRequested"));
                Session.SetStatus("Motion_Cancelled");
                return MotionOperationResult.Ok(LanguageManager.GetString("Motion_ManualStopped"), request.AxisId);
            }
            catch (Exception error)
            {
                failure = error;
                AppendLog(++_operationSequence, request.AxisId, LanguageManager.GetString(reciprocation is null ? "Motion_Jog" : "Motion_Reciprocating"),
                    "Motion_LogException", error.Message);
                throw;
            }
            finally
            {
                if (issued && !completed)
                {
                    try
                    {
                        await RecordOperationAsync("Motion_Stop", StopCapturedAxisAsync, null, true, CancellationToken.None, request.AxisId);
                        var elapsed = Stopwatch.StartNew();
                        while (Session.Snapshot.Axes.Single(axis => axis.AxisId == request.AxisId).IsMoving)
                        {
                            if (elapsed.Elapsed >= StopTimeout) throw new TimeoutException("轴停止确认超时：" + request.AxisId);
                            await Task.Delay(MotionPollInterval);
                            await Session.Manager.RefreshRuntimeDataAsync();
                        }
                    }
                    catch (Exception stopError) when (failure is not null)
                    {
                        throw new AggregateException("手动运动及停止失败。", failure, stopError);
                    }
                }
            }

            Task<MotionOperationResult> StopCapturedAxisAsync(CancellationToken token) => StopAndCheckAsync(request.AxisId, token);
            async Task IssueAsync(AxisManualMotionRequest command, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                EnsureOwnedAxisReady(request.AxisId);
                issued = true; // SDK 失败也可能已接受指令，因此调用前就归属并在退出时停止。
                var result = await RecordOperationAsync(reciprocation is null ? "Motion_Jog" : "Motion_Reciprocating", SendAsync, Inputs, true, token, request.AxisId);
                if (!result.Success) throw new InvalidOperationException(result.Message);
                Task<MotionOperationResult> SendAsync(CancellationToken sendToken) => Session.Manager.ExecuteAxisMotionAsync(command, sendToken);
                string Inputs() => JsonSerializer.Serialize(command);
            }
            async Task MoveAndWaitAsync(decimal target, CancellationToken token)
            {
                await IssueAsync(request with { Position = target }, token);
                var elapsed = Stopwatch.StartNew();
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var axis = EnsureOwnedAxisReady(request.AxisId);
                    if (axis.IsMotionDone == true && !axis.IsMoving && Math.Abs(axis.Position - target) <= PositionTolerance
                        && (!axis.CommandPosition.HasValue || Math.Abs(axis.CommandPosition.Value - target) <= PositionTolerance)) return;
                    if (elapsed.Elapsed >= reciprocation!.Timeout) throw new TimeoutException("轴到位超时：" + request.AxisId);
                    await Task.Delay(MotionPollInterval, token);
                    await Session.Manager.RefreshRuntimeDataAsync(token);
                }
            }
        }
    }

    private AxisRuntimeState EnsureOwnedAxisReady(string id)
    {
        var matches = Session.Snapshot.Axes.Where(axis => axis.AxisId == id).ToArray();
        if (!Session.IsConnected || !Session.IsStateConfirmed || matches.Length != 1)
            throw new InvalidOperationException("轴状态不可靠，已停止手动运动：" + id);
        var axis = matches[0];
        if (!axis.IsEnabled || axis.AlarmCode != 0 || axis.DriveAlarmActive == true || axis.DriveAlarmCode is > 0 || Session.Snapshot.EmergencyStopActive)
            throw new InvalidOperationException("轴未使能或存在报警/急停：" + id);
        return axis;
    }

    private async Task<MotionOperationResult> StopAndCheckAsync(string id, CancellationToken token)
    {
        var result = await Session.Manager.StopAsync(id, token);
        if (!result.Success) throw new InvalidOperationException(result.Message);
        return result;
    }

    public void CancelManualMotion() => _manualCancellation?.Cancel();
    private void NotifyManualRun()
    {
        OnPropertyChanged(nameof(IsManualRunActive));
        RefreshAccess();
    }
    private void RefreshManualAccess()
    {
        OnPropertyChanged(nameof(CanSelectAxis));
        OnPropertyChanged(nameof(CanEditParameters));
        OnPropertyChanged(nameof(CanJog));
        ClearAlarmCommand?.RaiseCanExecuteChanged();
        StartJogCommand?.RaiseCanExecuteChanged();
        ReciprocateCommand?.RaiseCanExecuteChanged();
        SaveSpeedParametersCommand?.RaiseCanExecuteChanged();
    }

    private async void OnReadbackTick(object? sender, EventArgs args)
    {
        if (!_isActive || !_readbackTask.IsCompleted || !Session.IsConnected || Session.IsBusy || !Session.HasAccess(Permission)) return;
        try
        {
            _readbackTask = Session.RefreshReadbackAsync(Permission);
            await _readbackTask;
        }
        catch (Exception error)
        {
            Session.ReportError(error);
        }
    }
    private void DisposeManualControls()
    {
        _manualDisposed = true;
        IsActive = false;
        _readbackTimer.Tick -= OnReadbackTick;
    }
    #endregion
}
