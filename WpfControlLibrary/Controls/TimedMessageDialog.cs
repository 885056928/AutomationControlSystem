using System.Windows;
using System.Windows.Threading;

namespace WpfControlLibrary.Controls;

/// <summary>复用统一信息弹窗，显示指定时长后自动关闭，也允许点击关闭按钮或按 Escape 提前关闭。</summary>
public class TimedMessageDialog : MessageDialog
{
    static TimedMessageDialog()
    {
        IsOpenProperty.OverrideMetadata(typeof(TimedMessageDialog), new PropertyMetadata(false, OnTimedOpenChanged));
    }

    public TimedMessageDialog()
    {
        _closeTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
        _closeTimer.Tick += OnCloseTimerTick;
        Loaded += OnTimedLoaded;
        Unloaded += OnTimedUnloaded;
        SetResourceReference(ConfirmTextProperty, "Dialog_Close");
    }

    private readonly DispatcherTimer _closeTimer;

    /// <summary>自动关闭时间，必须大于零；显示期间修改会从新设置的时长重新计时。</summary>
    public static readonly DependencyProperty AutoCloseDelayProperty = DependencyProperty.Register(
        nameof(AutoCloseDelay), typeof(TimeSpan), typeof(TimedMessageDialog),
        new PropertyMetadata(TimeSpan.FromSeconds(3), OnAutoCloseDelayChanged), IsValidAutoCloseDelay);

    public TimeSpan AutoCloseDelay
    {
        get => (TimeSpan)GetValue(AutoCloseDelayProperty);
        set => SetValue(AutoCloseDelayProperty, value);
    }

    /// <summary>自动、手动或外部将 IsOpen 改为 false 时触发一次，便于所属窗口同步关闭。</summary>
    public event EventHandler? Closed;

    private static bool IsValidAutoCloseDelay(object value) => (TimeSpan)value > TimeSpan.Zero;

    private static void OnAutoCloseDelayChanged(DependencyObject source, DependencyPropertyChangedEventArgs args)
    {
        ((TimedMessageDialog)source).RestartCloseTimer();
    }

    private static void OnTimedOpenChanged(DependencyObject source, DependencyPropertyChangedEventArgs args)
    {
        var dialog = (TimedMessageDialog)source;
        dialog.RestartCloseTimer();
        if (!(bool)args.NewValue) dialog.Closed?.Invoke(dialog, EventArgs.Empty);
    }

    /// <summary>只对已加载且打开的弹窗计时；卸载后重新显示时使用完整时长。</summary>
    private void RestartCloseTimer()
    {
        _closeTimer.Stop();
        if (!IsLoaded || !IsOpen) return;
        _closeTimer.Interval = AutoCloseDelay;
        _closeTimer.Start();
    }

    private void OnTimedLoaded(object sender, RoutedEventArgs args) => RestartCloseTimer();

    private void OnTimedUnloaded(object sender, RoutedEventArgs args) => _closeTimer.Stop();

    private void OnCloseTimerTick(object? sender, EventArgs args)
    {
        _closeTimer.Stop();
        // 保留 IsOpen 上的绑定；定时关闭只影响提示显示，不执行任何业务确认命令。
        if (IsOpen) SetCurrentValue(IsOpenProperty, false);
    }
}
