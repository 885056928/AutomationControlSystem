using System.Collections.ObjectModel;
using System.Windows.Input;
using Common.Mvvm;
using RecipeConfig.Models;
using RecipeConfig.Services;

namespace RecipeConfig.ViewModels;

public sealed class RecipeParametersViewModel : ObservableObject
{
    private readonly RecipeConfigService _configService;
    private RecipeDefinition? _selectedRecipe;
    private string _statusMessage = string.Empty;

    public RecipeParametersViewModel(RecipeConfigService configService)
    {
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
        RefreshCommand = new RelayCommand(_ => LoadRecipes());
        LoadRecipes();
    }

    public ObservableCollection<RecipeDefinition> Recipes { get; } = [];

    public RecipeDefinition? SelectedRecipe
    {
        get => _selectedRecipe;
        set => SetProperty(ref _selectedRecipe, value);
    }

    public string ConfigPath => _configService.ConfigPath;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public ICommand RefreshCommand { get; }

    private void LoadRecipes()
    {
        Recipes.Clear();
        foreach (var recipe in _configService.Load().Recipes)
        {
            Recipes.Add(recipe);
        }

        SelectedRecipe = Recipes.FirstOrDefault();
        StatusMessage = $"共 {Recipes.Count} 个配方";
    }
}