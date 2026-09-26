using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Language.Services;

namespace WpfControlLibrary.Controls;

[TemplatePart(Name = PasswordBoxPart, Type = typeof(PasswordBox))]
[TemplatePart(Name = VisibleTextBoxPart, Type = typeof(TextBox))]
[TemplatePart(Name = VisibilityTogglePart, Type = typeof(ToggleButton))]
public sealed class Passwork : Control
{
    public const string PasswordBoxPart = "PART_PasswordBox";
    public const string VisibleTextBoxPart = "PART_VisibleTextBox";
    public const string VisibilityTogglePart = "PART_VisibilityToggle";

    private PasswordBox? _passwordBox;
    private TextBox? _visibleTextBox;
    private ToggleButton? _visibilityToggle;
    private bool _isSynchronizing;

    static Passwork()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(Passwork),
            new FrameworkPropertyMetadata(typeof(Passwork)));

        FocusableProperty.OverrideMetadata(
            typeof(Passwork),
            new FrameworkPropertyMetadata(false));
    }

    public static readonly DependencyProperty PasswordProperty =
        DependencyProperty.Register(
            nameof(Password),
            typeof(string),
            typeof(Passwork),
            new FrameworkPropertyMetadata(
                string.Empty,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnPasswordPropertyChanged));

    public static readonly DependencyProperty IsPasswordVisibleProperty =
        DependencyProperty.Register(
            nameof(IsPasswordVisible),
            typeof(bool),
            typeof(Passwork),
            new FrameworkPropertyMetadata(
                false,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnIsPasswordVisiblePropertyChanged));

    public static readonly DependencyProperty CornerRadiusProperty =
        DependencyProperty.Register(
            nameof(CornerRadius),
            typeof(CornerRadius),
            typeof(Passwork),
            new FrameworkPropertyMetadata(new CornerRadius(4)));

    public static readonly DependencyProperty AccentBrushProperty =
        DependencyProperty.Register(
            nameof(AccentBrush),
            typeof(Brush),
            typeof(Passwork),
            new FrameworkPropertyMetadata(Brushes.SteelBlue));

    public static readonly DependencyProperty WatermarkProperty =
        DependencyProperty.Register(
            nameof(Watermark),
            typeof(string),
            typeof(Passwork),
            new FrameworkPropertyMetadata(string.Empty));

    public Passwork()
    {
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public string Password
    {
        get => GetValue(PasswordProperty) as string ?? string.Empty;
        set => SetValue(PasswordProperty, value);
    }

    public bool IsPasswordVisible
    {
        get => (bool)GetValue(IsPasswordVisibleProperty);
        set => SetValue(IsPasswordVisibleProperty, value);
    }

    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public string Watermark
    {
        get => GetValue(WatermarkProperty) as string ?? string.Empty;
        set => SetValue(WatermarkProperty, value);
    }

    public event EventHandler? PasswordChanged;

    public override void OnApplyTemplate()
    {
        DetachTemplateParts();
        base.OnApplyTemplate();

        _passwordBox = GetTemplateChild(PasswordBoxPart) as PasswordBox;
        _visibleTextBox = GetTemplateChild(VisibleTextBoxPart) as TextBox;
        _visibilityToggle = GetTemplateChild(VisibilityTogglePart) as ToggleButton;

        if (_passwordBox is not null)
        {
            _passwordBox.PasswordChanged += OnPasswordBoxPasswordChanged;
        }

        if (_visibleTextBox is not null)
        {
            _visibleTextBox.TextChanged += OnVisibleTextBoxTextChanged;
        }

        if (_visibilityToggle is not null)
        {
            _visibilityToggle.Checked += OnVisibilityToggleChanged;
            _visibilityToggle.Unchecked += OnVisibilityToggleChanged;
        }

        SynchronizeInputs();
        UpdateInputVisibility();
    }

    private static void OnPasswordPropertyChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (dependencyObject is not Passwork passwork)
        {
            return;
        }

        passwork.SynchronizeInputs();
        passwork.PasswordChanged?.Invoke(passwork, EventArgs.Empty);
    }

    private static void OnIsPasswordVisiblePropertyChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (dependencyObject is not Passwork passwork)
        {
            return;
        }

        passwork.UpdateInputVisibility();
        passwork.FocusActiveInput();
    }

    private void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        LanguageManager.LanguageChanged += OnLanguageChanged;
        SynchronizeInputs();
        UpdateInputVisibility();
    }

    private void OnUnloaded(object sender, RoutedEventArgs eventArgs)
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, EventArgs eventArgs)
    {
        UpdateToggleAccessibilityName();
    }

    private void OnPasswordBoxPasswordChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_isSynchronizing || _passwordBox is null)
        {
            return;
        }

        SetCurrentValue(PasswordProperty, _passwordBox.Password);
    }

    private void OnVisibleTextBoxTextChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (_isSynchronizing || _visibleTextBox is null)
        {
            return;
        }

        SetCurrentValue(PasswordProperty, _visibleTextBox.Text);
    }

    private void OnVisibilityToggleChanged(object sender, RoutedEventArgs eventArgs)
    {
        if (_visibilityToggle is null)
        {
            return;
        }

        SetCurrentValue(IsPasswordVisibleProperty, _visibilityToggle.IsChecked == true);
    }

    private void SynchronizeInputs()
    {
        _isSynchronizing = true;

        try
        {
            if (_passwordBox is not null && !string.Equals(_passwordBox.Password, Password, StringComparison.Ordinal))
            {
                _passwordBox.Password = Password;
            }

            if (_visibleTextBox is not null && !string.Equals(_visibleTextBox.Text, Password, StringComparison.Ordinal))
            {
                _visibleTextBox.Text = Password;
                _visibleTextBox.CaretIndex = _visibleTextBox.Text.Length;
            }
        }
        finally
        {
            _isSynchronizing = false;
        }
    }

    private void UpdateInputVisibility()
    {
        if (_passwordBox is not null)
        {
            _passwordBox.Visibility = IsPasswordVisible ? Visibility.Collapsed : Visibility.Visible;
        }

        if (_visibleTextBox is not null)
        {
            _visibleTextBox.Visibility = IsPasswordVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_visibilityToggle is not null)
        {
            _visibilityToggle.IsChecked = IsPasswordVisible;
            UpdateToggleAccessibilityName();
        }
    }

    private void UpdateToggleAccessibilityName()
    {
        if (_visibilityToggle is null)
        {
            return;
        }

        AutomationProperties.SetName(
            _visibilityToggle,
            IsPasswordVisible
                ? LanguageManager.GetString("Login_HidePassword")
                : LanguageManager.GetString("Login_ShowPassword"));
    }

    private void FocusActiveInput()
    {
        if (!IsKeyboardFocusWithin)
        {
            return;
        }

        Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            new Action(() =>
            {
                if (IsPasswordVisible)
                {
                    _visibleTextBox?.Focus();
                    if (_visibleTextBox is not null)
                    {
                        _visibleTextBox.CaretIndex = _visibleTextBox.Text.Length;
                    }
                }
                else
                {
                    _passwordBox?.Focus();
                }
            }));
    }

    private void DetachTemplateParts()
    {
        if (_passwordBox is not null)
        {
            _passwordBox.PasswordChanged -= OnPasswordBoxPasswordChanged;
        }

        if (_visibleTextBox is not null)
        {
            _visibleTextBox.TextChanged -= OnVisibleTextBoxTextChanged;
        }

        if (_visibilityToggle is not null)
        {
            _visibilityToggle.Checked -= OnVisibilityToggleChanged;
            _visibilityToggle.Unchecked -= OnVisibilityToggleChanged;
        }

        _passwordBox = null;
        _visibleTextBox = null;
        _visibilityToggle = null;
    }
}
