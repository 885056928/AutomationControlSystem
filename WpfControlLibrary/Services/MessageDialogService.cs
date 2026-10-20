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
        var window = new Window
        {
            Title = title ?? (kind == MessageDialogKind.Error ? "错误" : "提示"), Content = dialog,
            Width = Math.Min(560, SystemParameters.WorkArea.Width - 32), SizeToContent = SizeToContent.Height,
            MaxHeight = SystemParameters.WorkArea.Height - 32, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent,
            ShowInTaskbar = owner is null, WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner
        };
        if (owner is { IsVisible: true }) window.Owner = owner;
        window.SetBinding(Window.TitleProperty, new Binding(nameof(MessageDialog.Title)) { Source = dialog });
        var result = MessageDialogResult.Cancel;
        dialog.Confirmed += (_, _) => { result = MessageDialogResult.Yes; window.DialogResult = true; };
        dialog.Declined += (_, _) => { result = MessageDialogResult.No; window.DialogResult = false; };
        dialog.Cancelled += (_, _) => window.DialogResult = false;
        dialog.IsOpen = true;
        window.ShowDialog();
        return result;
    }
}

/// <summary>三项选择结果，关闭窗口等价取消。</summary>
public enum MessageDialogResult { Yes, No, Cancel }
