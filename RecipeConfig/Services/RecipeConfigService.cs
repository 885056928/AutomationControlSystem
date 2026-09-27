using System.IO;
using Common.Persistence;
using RecipeConfig.Models;

namespace RecipeConfig.Services;

public sealed class RecipeConfigService
{
    public const int CurrentSchemaVersion = 1;

    private readonly JsonFileStore<RecipeConfiguration> _store;

    public RecipeConfigService(string? configPath = null)
    {
        configPath ??= Path.Combine(
            AppContext.BaseDirectory,
            "Config",
            "RecipeConfig",
            "Recipes.json");

        _store = new JsonFileStore<RecipeConfiguration>(configPath);
    }

    public string ConfigPath => _store.FilePath;

    public RecipeConfiguration Load()
    {
        var configuration = _store.Load(CreateDefault);
        Normalize(configuration);
        return configuration;
    }

    public void Save(RecipeConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        Normalize(configuration);
        configuration.ModifiedAt = DateTimeOffset.UtcNow;
        _store.Save(configuration);
    }

    public RecipeConfiguration ResetToDefaults()
    {
        var configuration = CreateDefault();
        Save(configuration);
        return configuration;
    }

    public RecipeDefinition? GetRecipe(Guid recipeId)
    {
        return Load().Recipes.FirstOrDefault(recipe => recipe.Id == recipeId);
    }

    public void UpsertRecipe(RecipeDefinition recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        var configuration = Load();
        var existing = configuration.Recipes.FirstOrDefault(item => item.Id == recipe.Id);
        if (existing is null)
        {
            configuration.Recipes.Add(recipe);
        }
        else
        {
            configuration.Recipes[configuration.Recipes.IndexOf(existing)] = recipe;
        }

        Save(configuration);
    }

    public bool DeleteRecipe(Guid recipeId)
    {
        var configuration = Load();
        var removed = configuration.Recipes.RemoveAll(recipe => recipe.Id == recipeId) > 0;
        if (removed)
        {
            if (configuration.ActiveRecipeId == recipeId)
            {
                configuration.ActiveRecipeId = configuration.Recipes.FirstOrDefault()?.Id;
            }

            Save(configuration);
        }

        return removed;
    }

    public static RecipeConfiguration CreateDefault()
    {
        var defaultRecipe = new RecipeDefinition
        {
            Name = "默认配方",
            Code = "RECIPE-DEFAULT",
            Description = "设备调试用默认配方。",
            Parameters =
            [
                CreateParameter("Speed", "速度", "800", "mm/s", "运动速度"),
                CreateParameter("Temperature", "温度", "45", "°C", "工艺温度"),
                CreateParameter("Pressure", "压力", "0.55", "MPa", "气路压力"),
                CreateParameter("HoldTime", "保压时间", "1200", "ms", "保压持续时间")
            ]
        };

        var highPressureRecipe = new RecipeDefinition
        {
            Name = "高压配方",
            Code = "RECIPE-HP-01",
            Description = "高压产品测试配方。",
            Parameters =
            [
                CreateParameter("Speed", "速度", "650", "mm/s", "运动速度"),
                CreateParameter("Temperature", "温度", "52", "°C", "工艺温度"),
                CreateParameter("Pressure", "压力", "0.72", "MPa", "气路压力"),
                CreateParameter("HoldTime", "保压时间", "1800", "ms", "保压持续时间")
            ]
        };

        return new RecipeConfiguration
        {
            SchemaVersion = CurrentSchemaVersion,
            ActiveRecipeId = defaultRecipe.Id,
            Recipes = [defaultRecipe, highPressureRecipe]
        };
    }

    private static RecipeParameter CreateParameter(
        string key,
        string displayName,
        string value,
        string unit,
        string description)
    {
        return new RecipeParameter
        {
            Key = key,
            DisplayName = displayName,
            Value = value,
            Unit = unit,
            Description = description
        };
    }

    private static void Normalize(RecipeConfiguration configuration)
    {
        configuration.SchemaVersion = CurrentSchemaVersion;
        configuration.Recipes ??= [];

        foreach (var recipe in configuration.Recipes)
        {
            recipe.Id = recipe.Id == Guid.Empty ? Guid.NewGuid() : recipe.Id;
            recipe.Name = recipe.Name?.Trim() ?? string.Empty;
            recipe.Code = recipe.Code?.Trim() ?? string.Empty;
            recipe.Description ??= string.Empty;
            recipe.Version = string.IsNullOrWhiteSpace(recipe.Version) ? "1.0.0" : recipe.Version.Trim();
            recipe.Parameters ??= [];

            foreach (var parameter in recipe.Parameters)
            {
                parameter.Id = parameter.Id == Guid.Empty ? Guid.NewGuid() : parameter.Id;
                parameter.Key = parameter.Key?.Trim() ?? string.Empty;
                parameter.DisplayName = parameter.DisplayName?.Trim() ?? string.Empty;
                parameter.Value ??= string.Empty;
                parameter.Unit ??= string.Empty;
                parameter.Description ??= string.Empty;
            }
        }

        if (configuration.ActiveRecipeId is not null &&
            configuration.Recipes.All(recipe => recipe.Id != configuration.ActiveRecipeId))
        {
            configuration.ActiveRecipeId = configuration.Recipes.FirstOrDefault()?.Id;
        }
    }
}