using System.Windows;
using Common.Logging;
using Common.Services;
using Main.ViewModels;

namespace Main.Views;

public partial class ChangePasswordWindow : Window
{
    public ChangePasswordWindow(IUserService userService, ILogService? logService = null)
    {
        InitializeComponent();
        var viewModel = new ChangePasswordViewModel(userService, logService);
        viewModel.CloseRequested += OnCloseRequested;
        DataContext = viewModel;
    }

    private void OnCloseRequested(bool changed)
    {
        DialogResult = changed;
        Close();
    }
}
