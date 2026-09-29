using System.Collections.ObjectModel;
using System.Reflection;
using System.Windows.Input;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Mvvm;
using RecipeConfig.Models;
using RecipeConfig.Services;

namespace Tool.ViewModels;

public sealed class ToolMainViewModel : ObservableObject
{
    #region 属性

    private readonly BasicConfigService _basicConfigService;
    private readonly RecipeConfigService _recipeConfigService;
    private DeviceParameter? _selectedBasicParameter;
    private RecipeDefinition? _selectedRecipe;
    private RecipeParameter? _selectedRecipeParameter;
    private string _statusMessage = "就绪";

    public ObservableCollection<DeviceParameter> BasicParameters { get; } = [];

    public ObservableCollection<RecipeDefinition> Recipes { get; } = [];

    public DeviceParameter? SelectedBasicParameter
    {
        get => _selectedBasicParameter;
        set => SetProperty(ref _selectedBasicParameter, value);
    }

    public RecipeDefinition? SelectedRecipe
    {
        get => _selectedRecipe;
        set
        {
            if (SetProperty(ref _selectedRecipe, value))
            {
                SelectedRecipeParameter = value?.Parameters.FirstOrDefault();
            }
        }
    }

    public RecipeParameter? SelectedRecipeParameter
    {
        get => _selectedRecipeParameter;
        set => SetProperty(ref _selectedRecipeParameter, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string ToolVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";

    #endregion

    #region 命令

    public ICommand AddBasicParameterCommand { get; }

    public ICommand DeleteBasicParameterCommand { get; }

    public ICommand SaveBasicParametersCommand { get; }

    public ICommand ReloadBasicParametersCommand { get; }

    public ICommand ResetBasicParametersCommand { get; }

    public ICommand AddRecipeCommand { get; }

    public ICommand DeleteRecipeCommand { get; }

    public ICommand AddRecipeParameterCommand { get; }

    public ICommand DeleteRecipeParameterCommand { get; }

    public ICommand SaveRecipesCommand { get; }

    public ICommand ReloadRecipesCommand { get; }

    public ICommand ResetRecipesCommand { get; }

    public ICommand TestConnectionCommand { get; }

    #endregion

    #region 方法

    public ToolMainViewModel(
        BasicConfigService basicConfigService,
        RecipeConfigService recipeConfigService)
    {
        _basicConfigService = basicConfigService ?? throw new ArgumentNullException(nameof(basicConfigService));
        _recipeConfigService = recipeConfigService ?? throw new ArgumentNullException(nameof(recipeConfigService));

        AddBasicParameterCommand = new RelayCommand(_ => AddBasicParameter());
        DeleteBasicParameterCommand = new RelayCommand(_ => DeleteBasicParameter());
        SaveBasicParametersCommand = new RelayCommand(_ => SaveBasicParameters());
        ReloadBasicParametersCommand = new RelayCommand(_ => LoadBasicParameters());
        ResetBasicParametersCommand = new RelayCommand(_ => ResetBasicParameters());

        AddRecipeCommand = new RelayCommand(_ => AddRecipe());
        DeleteRecipeCommand = new RelayCommand(_ => DeleteRecipe());
        AddRecipeParameterCommand = new RelayCommand(_ => AddRecipeParameter());
        DeleteRecipeParameterCommand = new RelayCommand(_ => DeleteRecipeParameter());
        SaveRecipesCommand = new RelayCommand(_ => SaveRecipes());
        ReloadRecipesCommand = new RelayCommand(_ => LoadRecipes());
        ResetRecipesCommand = new RelayCommand(_ => ResetRecipes());
        TestConnectionCommand = new RelayCommand(_ => RunConnectionTest());

        LoadBasicParameters();
        LoadRecipes();
    }

    private void LoadBasicParameters()
    {
        var configuration = _basicConfigService.Load();
        BasicParameters.Clear();

        foreach (var parameter in configuration.Parameters)
        {
            BasicParameters.Add(parameter);
        }

        SelectedBasicParameter = BasicParameters.FirstOrDefault();
        StatusMessage = $"已加载 {BasicParameters.Count} 个设备参数。";
    }

    private void AddBasicParameter()
    {
        var suffix = BasicParameters.Count + 1;
        var parameter = new DeviceParameter
        {
            Key = $"NewParameter{suffix}",
            DisplayName = $"新参数 {suffix}",
            Category = "自定义",
            Description = "请填写参数说明。"
        };

        BasicParameters.Add(parameter);
        SelectedBasicParameter = parameter;
        StatusMessage = "已新增设备参数，保存后生效。";
    }

    private void DeleteBasicParameter()
    {
        if (SelectedBasicParameter is null)
        {
            StatusMessage = "请先选择要删除的设备参数。";
            return;
        }

        var parameter = SelectedBasicParameter;
        BasicParameters.Remove(parameter);
        SelectedBasicParameter = BasicParameters.FirstOrDefault();
        StatusMessage = $"已移除参数 {parameter.DisplayName}，保存后生效。";
    }

    private void SaveBasicParameters()
    {
        _basicConfigService.Save(new DeviceConfiguration
        {
            Parameters = BasicParameters.ToList()
        });
        StatusMessage = $"设备参数已保存：{DateTime.Now:HH:mm:ss}";
    }

    private void ResetBasicParameters()
    {
        _basicConfigService.ResetToDefaults();
        LoadBasicParameters();
        StatusMessage = "设备参数已恢复为默认配置。";
    }

    private void LoadRecipes()
    {
        var configuration = _recipeConfigService.Load();
        Recipes.Clear();

        foreach (var recipe in configuration.Recipes)
        {
            Recipes.Add(recipe);
        }

        SelectedRecipe = Recipes.FirstOrDefault(recipe => recipe.Id == configuration.ActiveRecipeId)
            ?? Recipes.FirstOrDefault();
        StatusMessage = $"已加载 {Recipes.Count} 个配方。";
    }

    private void AddRecipe()
    {
        var suffix = Recipes.Count + 1;
        var recipe = new RecipeDefinition
        {
            Name = $"新配方 {suffix}",
            Code = $"RECIPE-{suffix:000}",
            Description = "请填写配方说明。"
        };

        Recipes.Add(recipe);
        SelectedRecipe = recipe;
        StatusMessage = "已新增配方，保存后生效。";
    }

    private void DeleteRecipe()
    {
        if (SelectedRecipe is null)
        {
            StatusMessage = "请先选择要删除的配方。";
            return;
        }

        var recipe = SelectedRecipe;
        Recipes.Remove(recipe);
        SelectedRecipe = Recipes.FirstOrDefault();
        StatusMessage = $"已移除配方 {recipe.Name}，保存后生效。";
    }

    private void AddRecipeParameter()
    {
        if (SelectedRecipe is null)
        {
            StatusMessage = "请先选择配方。";
            return;
        }

        var suffix = SelectedRecipe.Parameters.Count + 1;
        var parameter = new RecipeParameter
        {
            Key = $"Parameter{suffix}",
            DisplayName = $"配方参数 {suffix}",
            Description = "请填写参数说明。"
        };

        SelectedRecipe.Parameters.Add(parameter);
        SelectedRecipeParameter = parameter;
        StatusMessage = "已新增配方参数，保存后生效。";
    }

    private void DeleteRecipeParameter()
    {
        if (SelectedRecipe is null || SelectedRecipeParameter is null)
        {
            StatusMessage = "请先选择要删除的配方参数。";
            return;
        }

        var parameter = SelectedRecipeParameter;
        SelectedRecipe.Parameters.Remove(parameter);
        SelectedRecipeParameter = SelectedRecipe.Parameters.FirstOrDefault();
        StatusMessage = $"已移除配方参数 {parameter.DisplayName}，保存后生效。";
    }

    private void SaveRecipes()
    {
        _recipeConfigService.Save(new RecipeConfiguration
        {
            ActiveRecipeId = SelectedRecipe?.Id,
            Recipes = Recipes.ToList()
        });
        StatusMessage = $"配方参数已保存：{DateTime.Now:HH:mm:ss}";
    }

    private void ResetRecipes()
    {
        _recipeConfigService.ResetToDefaults();
        LoadRecipes();
        StatusMessage = "配方参数已恢复为默认配置。";
    }

    private void RunConnectionTest()
    {
        var deviceCode = BasicParameters
            .FirstOrDefault(parameter => string.Equals(parameter.Key, "DeviceCode", StringComparison.OrdinalIgnoreCase))
            ?.Value ?? "UNKNOWN";

        StatusMessage = $"模拟连接测试通过 | 设备 {deviceCode} | {DateTime.Now:yyyy-MM-dd HH:mm:ss}";
    }

    #endregion
}