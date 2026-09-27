using System.Windows;
using RecipeConfig.Services;
using RecipeConfig.ViewModels;

namespace RecipeConfig.Views;

public partial class RecipeParametersWindow : Window
{
    public RecipeParametersWindow()
        : this(new RecipeConfigService())
    {
    }

    public RecipeParametersWindow(RecipeConfigService configService)
    {
        InitializeComponent();
        DataContext = new RecipeParametersViewModel(configService);
    }
}