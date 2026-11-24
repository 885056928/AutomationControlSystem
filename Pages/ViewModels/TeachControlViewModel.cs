using System.ComponentModel;
using System.Globalization;
using BasicConfig.Models;
using BasicConfig.ViewModels;
using Common.Mvvm;
using Hardware.Models;
using Motion.Models;
using Motion.Services;
using RunTimeData.Models;

namespace Pages.ViewModels;

/// <summary>将示教点草稿、实际位置读取和已保存点位的运动分开处理。</summary>
public sealed class TeachControlViewModel : ObservableObject, IDisposable
{
    public TeachControlViewModel(MotionControlSessionViewModel session, Func<bool> canMoveMachine, TeachPointConfigViewModel? editor = null)
    {
        _session = session;
        _canMoveMachine = canMoveMachine;
        _motion = new TeachMotionControl(session.Manager);
        Editor = editor ?? new TeachPointConfigViewModel();
        CaptureCommand = new AsyncRelayCommand(CaptureAsync, CanCapture, _session.ReportError);
        MoveCommand = new AsyncRelayCommand(MoveAsync, CanMove, _session.ReportError);
        StopCommand = new AsyncRelayCommand(StopAsync, CanStop, _session.ReportError);
        Editor.PropertyChanged += OnEditorChanged;
        _session.PropertyChanged += OnSessionChanged;
    }

    #region 属性
    private const string Permission = "TeachControl";
    private readonly MotionControlSessionViewModel _session;
    private readonly Func<bool> _canMoveMachine;
    private readonly TeachMotionControl _motion;
    private CancellationTokenSource? _moveCancellation;
    private TeachAxis? _unconfirmedAxis;
    private Task _readbackTask = Task.CompletedTask;
    private bool _active;
    private string _status = string.Empty;

    public TeachPointConfigViewModel Editor { get; }
    public bool IsMotionInterlocked => _moveCancellation is not null || _unconfirmedAxis is not null;
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string ActualPosition => ReadConfirmedAxis()?.Position.ToString("F3", CultureInfo.CurrentCulture) ?? "—";
    public string AxisName => CurrentIdentity()?.AxisName ?? "—";
    public string Availability
    {
        get
        {
            if (IsMotionInterlocked || Editor.IsEditing || Editor.SelectedPoint is not { } point) return string.Empty;
            if (!_canMoveMachine()) return "设备当前状态不允许示教运动。";
            if (!_session.IsStateConfirmed) return "轴状态未确认。";
            return _motion.GetMoveBlockReason(ToIdentity(point), point.Position) ?? string.Empty;
        }
    }
    #endregion

    #region 命令
    public AsyncRelayCommand CaptureCommand { get; }
    public AsyncRelayCommand MoveCommand { get; }
    public AsyncRelayCommand StopCommand { get; }
    #endregion

    #region 方法
    public void SetActive(bool active)
    {
        _active = active;
        RefreshAccess();
        if (active) Editor.LoadOnEntry();
        else CancelMotion();
    }

    public void CancelMotion() => _moveCancellation?.Cancel();

    public Task RefreshReadbackAsync()
    {
        if (!_active || CurrentIdentity() is null || !_readbackTask.IsCompleted || !_session.IsConnected || !_session.NormalAvailable(Permission))
            return Task.CompletedTask;
        _readbackTask = _session.RefreshReadbackAsync(Permission);
        return _readbackTask;
    }

    private bool CanCapture(object? parameter) => _active && Editor.IsEditing && !Editor.IsLocked && _session.NormalAvailable(Permission)
        && _canMoveMachine() && ReadConfirmedAxis() is { IsMoving: false, IsHomed: true, IsMotionDone: true };

    private bool CanMove(object? parameter) => _active && Editor.CanNavigate && Editor.SelectedPoint is not null &&
        _session.NormalAvailable(Permission) && !IsMotionInterlocked && string.IsNullOrEmpty(Availability);

    private bool CanStop(object? parameter) => _session.HasAccess(Permission) &&
        (_moveCancellation is { IsCancellationRequested: false } || _unconfirmedAxis is not null && _session.IsConnected && !_session.IsBusy);

    private Task CaptureAsync(object? parameter) => _session.ExecuteAsync(Permission, CapturePositionAsync);

    private async Task<MotionOperationResult> CapturePositionAsync(CancellationToken token)
    {
        var draft = Editor.Draft;
        var identity = CurrentIdentity();
        try
        {
            await _readbackTask;
            await _session.Manager.RefreshRuntimeDataAsync(token);
        }
        catch (Exception error)
        {
            Status = error.Message;
            throw;
        }
        if (!_active || !_session.HasAccess(Permission) || !_canMoveMachine() || draft is null || !ReferenceEquals(draft, Editor.Draft)
            || identity != CurrentIdentity() || ReadConfirmedAxis() is not { IsMoving: false, IsHomed: true, IsMotionDone: true } axis)
        {
            Status = "未能确认当前轴的实际位置。";
            return MotionOperationResult.Failed(Status);
        }
        draft.Position = axis.Position.ToString(CultureInfo.CurrentCulture);
        Status = "已将实际位置填入草稿，请确认后保存。";
        return MotionOperationResult.Ok(Status, axis.AxisId);
    }

    private async Task MoveAsync(object? parameter)
    {
        if (!CanMove(parameter) || Editor.SelectedPoint is not { } point) return;
        using var cancellation = new CancellationTokenSource();
        _moveCancellation = cancellation;
        Status = $"正在运动到示教点 {point.Name}…";
        RefreshInterlock();
        try
        {
            await _session.ExecuteAsync(Permission, MoveSelectedPointAsync);
        }
        finally
        {
            _moveCancellation = null;
            RefreshInterlock();
        }

        async Task<MotionOperationResult> MoveSelectedPointAsync(CancellationToken lifetime)
        {
            var identity = ToIdentity(point);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancellation.Token);
            try
            {
                await _readbackTask;
                await _session.Manager.RefreshRuntimeDataAsync(linked.Token);
                if (!_active || !_session.HasAccess(Permission) || !_canMoveMachine())
                    return SetFailure("示教操作条件已变更。");
                Editor.ValidateMotionPoint(point);
                var profile = point.Motion;
                var request = new AxisManualMotionRequest(identity.AxisName, AxisManualMotionMode.Absolute, point.Position, Motion: new AxisMotionParameters
                {
                    Velocity = profile.Velocity, StartVelocity = profile.StartVelocity, StopVelocity = profile.StopVelocity,
                    Acceleration = profile.Acceleration, Deceleration = profile.Deceleration, AccelerationJerk = profile.AccelerationJerk,
                    DecelerationJerk = profile.DecelerationJerk
                });
                var result = await _motion.MoveAsync(identity, request, TimeSpan.FromSeconds(point.TimeoutSeconds), linked.Token);
                Status = result.Message;
                return result;
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                Status = "示教运动已取消。";
                _session.SetStatus("Motion_Cancelled");
                return MotionOperationResult.Ok(Status, identity.AxisName);
            }
            catch (TeachMotionControl.StopUnconfirmedException error)
            {
                _unconfirmedAxis = identity;
                Status = error.Message;
                throw;
            }
            catch (Exception error)
            {
                Status = error.Message;
                throw;
            }
        }
    }

    private MotionOperationResult SetFailure(string message)
    {
        Status = message;
        return MotionOperationResult.Failed(message);
    }

    private Task StopAsync(object? parameter)
    {
        if (_moveCancellation is not null)
        {
            Status = "正在等待示教轴停止…";
            CancelMotion();
            StopCommand.RaiseCanExecuteChanged();
            return Task.CompletedTask;
        }
        return _session.ExecuteAsync(Permission, RetryStopAsync);
    }

    private async Task<MotionOperationResult> RetryStopAsync(CancellationToken token)
    {
        if (_unconfirmedAxis is not { } axis) return MotionOperationResult.Failed("没有待确认停止的轴。");
        try
        {
            await _session.Manager.RefreshRuntimeDataAsync(token);
            await _motion.StopAsync(axis);
            _unconfirmedAxis = null;
            Status = "示教轴已停止。";
            RefreshInterlock();
            return MotionOperationResult.Ok(Status, axis.AxisName);
        }
        catch (Exception error)
        {
            Status = error.Message;
            throw;
        }
    }

    private TeachAxis? CurrentIdentity() => Editor.IsEditing
        ? Editor.DraftAxis is { } axis ? new TeachAxis(axis.AxisName, axis.AxisNo, axis.ControllerId.Trim()) : null
        : Editor.SelectedPoint is { } point ? ToIdentity(point) : null;

    private AxisRuntimeState? ReadConfirmedAxis() => _session.IsStateConfirmed && CurrentIdentity() is { } identity ? _motion.ReadAxis(identity) : null;
    private static TeachAxis ToIdentity(TeachPointConfiguration point) => new(point.AxisName, point.AxisNo, point.ControllerId);

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(Editor.SelectedPoint) or nameof(Editor.DraftAxis) or nameof(Editor.CanNavigate)) RefreshState();
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(_session.Snapshot) or nameof(_session.IsStateConfirmed) or nameof(_session.IsBusy)) RefreshAccess();
    }

    public void RefreshAccess()
    {
        var hasAccess = _session.HasAccess(Permission);
        if (!hasAccess) CancelMotion();
        Editor.IsLocked = !hasAccess || IsMotionInterlocked;
        RefreshState();
    }

    private void RefreshInterlock()
    {
        RefreshAccess();
        OnPropertyChanged(nameof(IsMotionInterlocked));
    }

    private void RefreshState()
    {
        OnPropertyChanged(nameof(ActualPosition));
        OnPropertyChanged(nameof(AxisName));
        OnPropertyChanged(nameof(Availability));
        CaptureCommand.RaiseCanExecuteChanged();
        MoveCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
    }

    public void Dispose()
    {
        SetActive(false);
        Editor.PropertyChanged -= OnEditorChanged;
        _session.PropertyChanged -= OnSessionChanged;
    }
    #endregion
}
