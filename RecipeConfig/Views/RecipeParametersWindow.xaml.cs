using System.Windows;
using RecipeConfig.Services;
using RecipeConfig.ViewModels;
using Common.Services;

namespace RecipeConfig.Views;

public partial class RecipeParametersWindow : Window
{
    public RecipeParametersWindow()
        : this(new RecipeConfigService(appConfig: new AppConfigService()))
    {
    }

    public RecipeParametersWindow(RecipeConfigService configService, IUserService? users = null)
    {
        InitializeComponent();
        var viewModel = new RecipeParametersViewModel(configService, users);
        viewModel.CloseRequested += OnCloseRequested;
        DataContext = viewModel;
    }

    public bool IsSaved { get; private set; }

    private void OnCloseRequested(bool saved)
    {
        IsSaved = saved;
        Close();
    }

    private void OnHeaderMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 1 && e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is RecipeParametersViewModel viewModel)
        {
            viewModel.CloseRequested -= OnCloseRequested;
            viewModel.Dispose();
        }
        base.OnClosed(e);
    }
}
