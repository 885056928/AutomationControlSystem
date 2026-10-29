using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace WpfControlLibrary.Controls;

/// <summary>统一信息、错误及确认弹窗；业务状态和操作仍由绑定的命令管理。</summary>
public partial class MessageDialog : UserControl, INotifyPropertyChanged
{
    public MessageDialog()
    {
        InitializeComponent();
        SetResourceReference(TitleProperty, "Dialog_InformationTitle");
        SetResourceReference(ConfirmTextProperty, "Dialog_Confirm");
        SetResourceReference(CancelTextProperty, "Dialog_Cancel");
        SetResourceReference(NoTextProperty, "Dialog_No");
        Visibility = Visibility.Collapsed;
    }

    private Window? _host;
    private IInputElement? _previousFocus;
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? Confirmed;
    public event EventHandler? Cancelled;
    public event EventHandler? Declined;

    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(nameof(IsOpen), typeof(bool), typeof(MessageDialog), new PropertyMetadata(false, OnOpenChanged));
    public static readonly DependencyProperty FocusReturnTargetProperty = DependencyProperty.Register(nameof(FocusReturnTarget), typeof(UIElement), typeof(MessageDialog), new PropertyMetadata(null));
    public static readonly DependencyProperty ShowBusyProgressProperty = DependencyProperty.Register(nameof(ShowBusyProgress), typeof(bool), typeof(MessageDialog), new PropertyMetadata(true, OnBusyChanged));
    public static readonly DependencyProperty IsBusyProperty = DependencyProperty.Register(nameof(IsBusy), typeof(bool), typeof(MessageDialog), new PropertyMetadata(false, OnBusyChanged));
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(MessageDialog), new PropertyMetadata("提示"));
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(nameof(Message), typeof(string), typeof(MessageDialog), new PropertyMetadata(""));
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(MessageDialogKind), typeof(MessageDialog), new PropertyMetadata(MessageDialogKind.Information, OnKindChanged));
    public static readonly DependencyProperty ShowCancelButtonProperty = DependencyProperty.Register(nameof(ShowCancelButton), typeof(bool), typeof(MessageDialog), new PropertyMetadata(false));
    public static readonly DependencyProperty ConfirmTextProperty = DependencyProperty.Register(nameof(ConfirmText), typeof(string), typeof(MessageDialog), new PropertyMetadata("确定"));
    public static readonly DependencyProperty CancelTextProperty = DependencyProperty.Register(nameof(CancelText), typeof(string), typeof(MessageDialog), new PropertyMetadata("取消"));
    public static readonly DependencyProperty ConfirmCommandProperty = DependencyProperty.Register(nameof(ConfirmCommand), typeof(ICommand), typeof(MessageDialog), new PropertyMetadata(null, OnConfirmCommandChanged));
    public static readonly DependencyProperty CancelCommandProperty = DependencyProperty.Register(nameof(CancelCommand), typeof(ICommand), typeof(MessageDialog));
    public static readonly DependencyProperty ShowNoButtonProperty = DependencyProperty.Register(nameof(ShowNoButton), typeof(bool), typeof(MessageDialog), new PropertyMetadata(false));
    public static readonly DependencyProperty NoTextProperty = DependencyProperty.Register(nameof(NoText), typeof(string), typeof(MessageDialog), new PropertyMetadata("否"));
    public static readonly DependencyProperty NoCommandProperty = DependencyProperty.Register(nameof(NoCommand), typeof(ICommand), typeof(MessageDialog), new PropertyMetadata(null, OnConfirmCommandChanged));

    /// <summary>连续弹窗切换时指定最终恢复焦点的控件；未指定时沿用打开前的焦点。</summary>
    public UIElement? FocusReturnTarget { get => (UIElement?)GetValue(FocusReturnTargetProperty); set => SetValue(FocusReturnTargetProperty, value); }
    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }
    /// <summary>等待模式是否显示进度条，自动关闭的完成提示可关闭此项而继续阻止手动确认。</summary>
    public bool ShowBusyProgress { get => (bool)GetValue(ShowBusyProgressProperty); set => SetValue(ShowBusyProgressProperty, value); }
    public bool IsBusyProgressVisible => IsBusy && ShowBusyProgress;
    /// <summary>等待业务完成的模式，隐藏操作按钮并阻止手动关闭，由业务状态自动关闭。</summary>
    public bool IsBusy { get => (bool)GetValue(IsBusyProperty); set => SetValue(IsBusyProperty, value); }
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Message { get => (string)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }
    public MessageDialogKind Kind { get => (MessageDialogKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public bool ShowCancelButton { get => (bool)GetValue(ShowCancelButtonProperty); set => SetValue(ShowCancelButtonProperty, value); }
    public string ConfirmText { get => (string)GetValue(ConfirmTextProperty); set => SetValue(ConfirmTextProperty, value); }
    public string CancelText { get => (string)GetValue(CancelTextProperty); set => SetValue(CancelTextProperty, value); }
    public ICommand? ConfirmCommand { get => (ICommand?)GetValue(ConfirmCommandProperty); set => SetValue(ConfirmCommandProperty, value); }
    public ICommand? CancelCommand { get => (ICommand?)GetValue(CancelCommandProperty); set => SetValue(CancelCommandProperty, value); }
    public bool ShowNoButton { get => (bool)GetValue(ShowNoButtonProperty); set => SetValue(ShowNoButtonProperty, value); }
    public string NoText { get => (string)GetValue(NoTextProperty); set => SetValue(NoTextProperty, value); }
    public ICommand? NoCommand { get => (ICommand?)GetValue(NoCommandProperty); set => SetValue(NoCommandProperty, value); }
    public string KindSymbol => Kind switch { MessageDialogKind.Error => "!", MessageDialogKind.Confirmation => "?", _ => "i" };
    public bool CanConfirm => !IsBusy && (ConfirmCommand?.CanExecute(null) ?? true);
    public bool CanDecline => !IsBusy && (NoCommand?.CanExecute(null) ?? true);

    private static void OnBusyChanged(DependencyObject source, DependencyPropertyChangedEventArgs args)
    {
        var dialog = (MessageDialog)source;
        dialog.OnCanExecuteChanged(dialog, EventArgs.Empty);
        dialog.PropertyChanged?.Invoke(dialog, new PropertyChangedEventArgs(nameof(IsBusyProgressVisible)));
        if (dialog.IsOpen) dialog.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(dialog.FocusDefaultButton));
    }

    private static void OnKindChanged(DependencyObject source, DependencyPropertyChangedEventArgs args) => ((MessageDialog)source).PropertyChanged?.Invoke(source, new PropertyChangedEventArgs(nameof(KindSymbol)));

    private static void OnConfirmCommandChanged(DependencyObject source, DependencyPropertyChangedEventArgs args)
    {
        var dialog = (MessageDialog)source;
        if (args.OldValue is ICommand oldCommand) CanExecuteChangedEventManager.RemoveHandler(oldCommand, dialog.OnCanExecuteChanged);
        if (args.NewValue is ICommand newCommand) CanExecuteChangedEventManager.AddHandler(newCommand, dialog.OnCanExecuteChanged);
        dialog.OnCanExecuteChanged(dialog, EventArgs.Empty);
    }

    private void OnCanExecuteChanged(object? sender, EventArgs args)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanConfirm)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanDecline)));
    }

    private static void OnOpenChanged(DependencyObject source, DependencyPropertyChangedEventArgs args)
    {
        var dialog = (MessageDialog)source;
        dialog.SetCurrentValue(VisibilityProperty, (bool)args.NewValue ? Visibility.Visible : Visibility.Collapsed);
        if (dialog.IsOpen) dialog.ActivateModal();
        else dialog.DeactivateModal(true);
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        // 独立启动提示可早于应用主题初始化；只有缺失主题时使用库内暗色回退。
        if (TryFindResource("CanvasBrush") is null)
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative) });
        if (IsOpen) ActivateModal();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args) => DeactivateModal(false);

    /// <summary>阻断同窗口背景输入，焦点循环及 Escape 取消由控件统一处理。</summary>
    private void ActivateModal()
    {
        if (!IsLoaded || _host is not null) return;
        _previousFocus = Keyboard.FocusedElement;
        _host = Window.GetWindow(this);
        if (_host is null) return;
        _host.PreviewGotKeyboardFocus += OnHostPreviewGotKeyboardFocus;
        _host.PreviewMouseDown += OnHostPreviewMouseDown;
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(FocusDefaultButton));
    }

    private void DeactivateModal(bool restoreFocus)
    {
        if (_host is null) return;
        _host.PreviewGotKeyboardFocus -= OnHostPreviewGotKeyboardFocus;
        _host.PreviewMouseDown -= OnHostPreviewMouseDown;
        _host = null;
        // 后续弹窗打开前的焦点可能属于已关闭的等待框，允许视图指定真正的来源控件。
        var returnTarget = FocusReturnTarget ?? _previousFocus as UIElement;
        if (restoreFocus && returnTarget is { IsVisible: true } previous)
        {
            if (previous.IsEnabled) previous.Focus();
            else if (IsBusy || FocusReturnTarget is not null)
            {
                // 等异步命令恢复按钮可用后再恢复焦点，避免停留在隐藏的等待框。
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
                {
                    if (!IsOpen && previous.IsVisible && previous.IsEnabled) previous.Focus();
                }));
            }
        }
        _previousFocus = null;
    }

    private void FocusDefaultButton()
    {
        if (!IsLoaded || !IsOpen) return;
        if (IsBusy) Focus();
        else (ShowCancelButton ? CancelButton : ShowNoButton ? NoButton : ConfirmButton).Focus();
    }

    private void OnHostPreviewGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs args)
    {
        if (args.NewFocus is DependencyObject target && target != this && !IsAncestorOf(target)) args.Handled = true;
    }

    private void OnHostPreviewMouseDown(object sender, MouseButtonEventArgs args)
    {
        if (args.OriginalSource is DependencyObject target && !IsAncestorOf(target)) args.Handled = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key != Key.Escape || !IsOpen) return;
        args.Handled = true;
        if (IsBusy) return;
        if (ShowCancelButton) Cancel();
        else if (ShowNoButton) Decline();
        else Confirm();
    }

    private void OnConfirmClick(object sender, RoutedEventArgs args) => Confirm();
    private void OnCancelClick(object sender, RoutedEventArgs args) => Cancel();
    private void OnNoClick(object sender, RoutedEventArgs args) => Decline();

    private void Decline()
    {
        if (!IsOpen || !CanDecline) return;
        if (NoCommand is { } command) command.Execute(null);
        else SetCurrentValue(IsOpenProperty, false);
        Declined?.Invoke(this, EventArgs.Empty);
    }

    private void Confirm()
    {
        if (!IsOpen || !CanConfirm) return;
        if (ConfirmCommand is { } command) command.Execute(null);
        else SetCurrentValue(IsOpenProperty, false);
        Confirmed?.Invoke(this, EventArgs.Empty);
    }

    private void Cancel()
    {
        if (!IsOpen || IsBusy || CancelCommand is { } command && !command.CanExecute(null)) return;
        if (CancelCommand is { } cancel) cancel.Execute(null);
        else SetCurrentValue(IsOpenProperty, false);
        Cancelled?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>弹窗语义类型；标题、正文和按钮文字可独立配置。</summary>
public enum MessageDialogKind { Information, Error, Confirmation }
