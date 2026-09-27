using System.IO;
using RecipeConfig.Models;
using RecipeConfig.Services;

namespace Tests;

public sealed class RecipeConfigServiceTests
{
    [Fact]
    public void RecipeConfigService_CreatesDefaultsAndPersistsRecipeChanges()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"recipe-config-tests-{Guid.NewGuid():N}");
        var configPath = Path.Combine(directory, "Recipes.json");

        try
        {
            var service = new RecipeConfigService(configPath);
            var configuration = service.Load();

            Assert.Equal(RecipeConfigService.CurrentSchemaVersion, configuration.SchemaVersion);
            Assert.Equal(2, configuration.Recipes.Count);
            Assert.All(configuration.Recipes, recipe => Assert.Equal(4, recipe.Parameters.Count));
            Assert.True(File.Exists(configPath));

            var recipe = configuration.Recipes[0];
            recipe.Name = "测试配方";
            recipe.Parameters[0].Value = "999";
            service.Save(configuration);

            var reloaded = new RecipeConfigService(configPath).Load();
            var updatedRecipe = reloaded.Recipes.Single(item => item.Id == recipe.Id);
            Assert.Equal("测试配方", updatedRecipe.Name);
            Assert.Equal("999", updatedRecipe.Parameters[0].Value);

            service.DeleteRecipe(recipe.Id);
            Assert.Single(service.Load().Recipes);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void RecipeConfigService_ResetRestoresDefaultRecipes()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"recipe-config-reset-tests-{Guid.NewGuid():N}");
        var configPath = Path.Combine(directory, "Recipes.json");

        try
        {
            var service = new RecipeConfigService(configPath);
            var emptyConfiguration = service.Load();
            emptyConfiguration.Recipes.Clear();
            service.Save(emptyConfiguration);
            service.ResetToDefaults();

            Assert.Equal(2, service.Load().Recipes.Count);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}