using System.Windows;
using System.Windows.Data;
using WpfControlLibrary.Controls;

namespace WpfControlLibrary.Services;

/// <summary>启动或独立提示使用的模态窗口入口，与页内确认共用 MessageDialog 控件。</summary>
public static class MessageDialogService
{
    public static void ShowInformation(string message, string? title = null, string? confirmText = null, Window? owner = null)
    {
        Show(message, title, MessageDialogKind.Information, false, confirmText, null, owner);
    }

    /// <summary>显示可手动关闭的定时信息窗口，显示指定时长后自动返回；须在 UI 线程调用。</summary>
    public static void ShowTimedInformation(string message, TimeSpan autoCloseDelay, string? title = null, string? closeText = null, Window? owner = null)
    {
        var window = CreateTimedInformationWindow(message, autoCloseDelay, title, closeText, owner);
        try
        {
            window.ShowDialog();
        }
        finally
        {
            // ShowDialog 异常返回时同样停止控件计时，工厂注册的关闭事件负责回收窗口。
            ((TimedMessageDialog)window.Content).IsOpen = false;
        }
    }

    /// <summary>创建可跟踪生命周期的独立定时信息窗口，供视图协调进度及完成窗口的切换。</summary>
    public static Window CreateTimedInformationWindow(string message, TimeSpan autoCloseDelay, string? title = null, string? closeText = null, Window? owner = null)
    {
        var dialog = new TimedMessageDialog { Message = message, AutoCloseDelay = autoCloseDelay };
        if (title is not null) dialog.Title = title;
        if (closeText is not null) dialog.ConfirmText = closeText;
        owner ??= Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive && window.IsVisible);
        var window = CreateWindow(dialog, owner);
        if (owner is not null) window.Resources.MergedDictionaries.Add(owner.Resources);
        dialog.Closed += OnTimedDialogClosed;
        window.Closed += OnTimedWindowClosed;
        dialog.IsOpen = true;
        return window;

        void OnTimedDialogClosed(object? sender, EventArgs args)
        {
            window.Close();
        }

        void OnTimedWindowClosed(object? sender, EventArgs args)
        {
            // 原生关闭及所属窗口退出也结束控件状态；先解除事件，防止关闭递归。
            dialog.Closed -= OnTimedDialogClosed;
            window.Closed -= OnTimedWindowClosed;
            dialog.IsOpen = false;
        }
    }

    public static void ShowError(string message, string? title = null, string? confirmText = null, Window? owner = null)
    {
        Show(message, title, MessageDialogKind.Error, false, confirmText, null, owner);
    }

    /// <summary>仅明确点击确认返回 true；取消、Escape 或关闭窗口均返回 false。</summary>
    public static bool Confirm(string message, string? title = null, string? confirmText = null, string? cancelText = null, Window? owner = null)
    {
        return Show(message, title, MessageDialogKind.Confirmation, true, confirmText, cancelText, owner) == MessageDialogResult.Yes;
    }

    /// <summary>是、否、取消三项选择分别返回，不把否与取消混为一谈。</summary>
    public static MessageDialogResult Choose(string message, string? title = null, string? yesText = null, string? noText = null, string? cancelText = null, Window? owner = null)
    {
        return Show(message, title, MessageDialogKind.Confirmation, true, yesText, cancelText, owner, true, noText);
    }

    /// <summary>创建由调用方管理显示和关闭的独立等待窗口，业务完成条件由 ViewModel 控制。</summary>
    public static Window CreateBusyWindow(string message, string title, Window owner, bool showProgress = true)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var dialog = new MessageDialog { Message = message, Title = title, IsBusy = true, ShowBusyProgress = showProgress, IsOpen = true };
        var window = CreateWindow(dialog, owner);
        // 独立窗口不在主界面的逻辑树中，显式沿用所属窗口的主题资源。
        window.Resources.MergedDictionaries.Add(owner.Resources);
        return window;
    }

    private static MessageDialogResult Show(string message, string? title, MessageDialogKind kind, bool showCancel, string? confirmText, string? cancelText, Window? owner, bool showNo = false, string? noText = null)
    {
        var dialog = new MessageDialog { Message = message, Kind = kind, ShowCancelButton = showCancel, ShowNoButton = showNo };
        if (title is not null) dialog.Title = title;
        else dialog.SetResourceReference(MessageDialog.TitleProperty, kind switch
        {
            MessageDialogKind.Error => "Dialog_ErrorTitle", MessageDialogKind.Confirmation => "Dialog_ConfirmationTitle", _ => "Dialog_InformationTitle"
        });
        if (confirmText is not null) dialog.ConfirmText = confirmText;
        else if (showNo) dialog.SetResourceReference(MessageDialog.ConfirmTextProperty, "Dialog_Yes");
        if (cancelText is not null) dialog.CancelText = cancelText;
        if (noText is not null) dialog.NoText = noText;
        owner ??= Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive && window.IsVisible);
        var window = CreateWindow(dialog, owner);
        var result = MessageDialogResult.Cancel;
        dialog.Confirmed += (_, _) => { result = MessageDialogResult.Yes; window.DialogResult = true; };
        dialog.Declined += (_, _) => { result = MessageDialogResult.No; window.DialogResult = false; };
        dialog.Cancelled += (_, _) => window.DialogResult = false;
        dialog.IsOpen = true;
        window.ShowDialog();
        return result;
    }

    /// <summary>复用统一窗口外观，普通确认和等待窗口保持相同的尺寸及所属关系。</summary>
    private static Window CreateWindow(MessageDialog dialog, Window? owner)
    {
        var window = new Window
        {
            Content = dialog,
            Width = Math.Min(560, SystemParameters.WorkArea.Width - 32), SizeToContent = SizeToContent.Height,
            MaxHeight = SystemParameters.WorkArea.Height - 32, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent,
            ShowInTaskbar = owner is null, WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner
        };
        if (owner is { IsVisible: true }) window.Owner = owner;
        window.SetBinding(Window.TitleProperty, new Binding(nameof(MessageDialog.Title)) { Source = dialog });
        return window;
    }
}

/// <summary>三项选择结果，关闭窗口等价取消。</summary>
public enum MessageDialogResult { Yes, No, Cancel }
