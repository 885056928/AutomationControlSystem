using System.IO;
using Main.ViewModels;
using RecipeConfig.Services;
using RunTimeData.Services;

namespace Tests;

public sealed class MainRecipeSelectionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"main-recipe-selection-{Guid.NewGuid():N}");

    [Fact]
    public void SelectingRecipe_UpdatesDiskRuntimeAndReopenedSelection()
    {
        var runtime = new RuntimeParameterStore();
        var service = new RecipeConfigService(Path.Combine(_directory, "recipes.json"), runtime);
        var users = new FakeUserService();
        users.Authenticate("admin", "123456");
        using var vm = new MainViewModel("admin", users, service);
        var recipe = vm.Recipes[1];
        vm.SelectedRecipe = recipe;
        Assert.Equal(recipe.Id, runtime.Recipes!.ActiveRecipeId);
        Assert.Equal(recipe.Name, vm.CurrentRecipeName);
        using var reopened = new MainViewModel("admin", users, service);
        Assert.Equal(recipe.Id, reopened.SelectedRecipe!.Id);
    }

    [Fact]
    public void FailedOrUnauthorizedSwitch_PreservesSelectionAndSavedData()
    {
        var runtime = new RuntimeParameterStore();
        var service = new RecipeConfigService(Path.Combine(_directory, "recipes.json"), runtime);
        var users = new FakeUserService();
        users.Authenticate("admin", "123456");
        using var vm = new MainViewModel("admin", users, service);
        var previous = vm.SelectedRecipe;
        var original = File.ReadAllText(service.ConfigPath);
        using (var locked = new FileStream(service.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            vm.SelectedRecipe = vm.Recipes[1];
        Assert.Same(previous, vm.SelectedRecipe);
        Assert.Equal(previous!.Id, runtime.Recipes!.ActiveRecipeId);
        Assert.Equal(original, File.ReadAllText(service.ConfigPath));
        users.SignOut();
        vm.SelectedRecipe = vm.Recipes[1];
        Assert.Same(previous, vm.SelectedRecipe);
        Assert.Equal(original, File.ReadAllText(service.ConfigPath));
    }

    [Fact]
    public void DisabledRecipe_CannotBeActivatedEvenWhenStaleMenuSaysEnabled()
    {
        var service = new RecipeConfigService(Path.Combine(_directory, "recipes.json"), new RuntimeParameterStore());
        var users = new FakeUserService();
        users.Authenticate("admin", "123456");
        using var vm = new MainViewModel("admin", users, service);
        var previous = vm.SelectedRecipe;
        var config = service.Load();
        config.Recipes[1].IsEnabled = false;
        service.Save(config);
        vm.SelectedRecipe = vm.Recipes[1];
        Assert.Same(previous, vm.SelectedRecipe);
        Assert.Equal(previous!.Id, service.Load().ActiveRecipeId);
    }

    [Fact]
    public async Task ComboBox_FailedSwitchRestoresVisibleSelection()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var service = new RecipeConfigService(Path.Combine(_directory, "binding.json"), new RuntimeParameterStore());
            var users = new FakeUserService();
            users.Authenticate("admin", "123456");
            using var vm = new MainViewModel("admin", users, service);
            var selector = new System.Windows.Controls.ComboBox { ItemsSource = vm.Recipes, DataContext = vm };
            selector.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
                new System.Windows.Data.Binding(nameof(vm.SelectedRecipe)) { Mode = System.Windows.Data.BindingMode.TwoWay });
            var previous = selector.SelectedItem;
            using (var locked = new FileStream(service.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                selector.SelectedItem = vm.Recipes[1];
                var frame = new System.Windows.Threading.DispatcherFrame();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                Assert.Same(previous, selector.SelectedItem);
            }
            selector.SelectedItem = vm.Recipes[1];
            Assert.Equal(vm.Recipes[1].Id, service.Load().ActiveRecipeId);
        });
    }

    [Fact]
    public void NoActiveRecipe_RemainsUnselectedUntilUserActivatesFirstRecipe()
    {
        var runtime = new RuntimeParameterStore();
        var service = new RecipeConfigService(Path.Combine(_directory, "unselected.json"), runtime);
        var config = service.Load();
        config.ActiveRecipeId = null;
        config.Recipes.RemoveRange(1, config.Recipes.Count - 1);
        service.Save(config);
        var users = new FakeUserService();
        users.Authenticate("admin", "123456");
        using var vm = new MainViewModel("admin", users, service);
        Assert.Null(vm.SelectedRecipe);
        vm.SelectedRecipe = vm.Recipes[0];
        Assert.Equal(vm.Recipes[0].Id, runtime.Recipes!.ActiveRecipeId);
        Assert.Equal(vm.Recipes[0].Id, service.Load().ActiveRecipeId);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
