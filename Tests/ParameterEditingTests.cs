using System.IO;
using BasicConfig.Services;
using BasicConfig.ViewModels;
using RecipeConfig.Services;
using RecipeConfig.ViewModels;
using RunTimeData.Services;

namespace Tests;

public sealed class ParameterEditingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"parameter-edit-{Guid.NewGuid():N}");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeviceDraft_OnlySaveChangesDiskAndRuntime(bool save)
    {
        var runtime = new RuntimeParameterStore();
        var service = new BasicConfigService(Path.Combine(_directory, "device.json"), runtime);
        using var vm = new DeviceParametersViewModel(service);
        var original = File.ReadAllText(service.ConfigPath);
        var snapshot = runtime.Device;
        bool? closed = null;
        vm.CloseRequested += result => closed = result;
        vm.DeviceCode = "DEVICE-EDITED";
        vm.StationName = "STATION-EDITED";
        vm.BatchNumber = "BATCH-001";
        vm.WaferNumber = "WAFER-001";
        vm.TapeNumber = "TAPE-001";
        Assert.Same(snapshot, runtime.Device);
        Assert.Equal(original, File.ReadAllText(service.ConfigPath));
        (save ? vm.SaveCommand : vm.CancelCommand).Execute(null);
        Assert.Equal(save, closed);
        Assert.Equal(save ? "DEVICE-EDITED" : "DEVICE-001", runtime.Device!.Parameters.Single(p => p.Key == "DeviceCode").Value);
        using var reopened = new DeviceParametersViewModel(service);
        Assert.Equal(save ? "DEVICE-EDITED" : "DEVICE-001", reopened.DeviceCode);
        Assert.Equal(save ? "STATION-EDITED" : "ASSEMBLY-01", reopened.StationName);
        Assert.Equal(save ? "BATCH-001" : string.Empty, reopened.BatchNumber);
        Assert.Equal(save ? "WAFER-001" : string.Empty, reopened.WaferNumber);
        Assert.Equal(save ? "TAPE-001" : string.Empty, reopened.TapeNumber);
        Assert.Equal(save ? "BATCH-001" : string.Empty, runtime.Device!.Parameters.Single(p => p.Key == "BatchNumber").Value);
        Assert.Equal(9, reopened.Parameters.Count);
        if (!save) Assert.Equal(original, File.ReadAllText(service.ConfigPath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecipeDraft_AllEditsCommitTogetherOrAreDiscarded(bool save)
    {
        var runtime = new RuntimeParameterStore();
        var service = new RecipeConfigService(Path.Combine(_directory, "recipes.json"), runtime);
        using var vm = new RecipeParametersViewModel(service);
        var original = File.ReadAllText(service.ConfigPath);
        var snapshot = runtime.Recipes;
        var id = vm.SelectedRecipe!.Id;
        var originalName = vm.SelectedRecipe.Name;
        bool? closed = null;
        vm.CloseRequested += result => closed = result;
        vm.SelectedRecipe.Name = "修改配方";
        vm.SelectedRecipe.Code = "EDITED";
        vm.SelectedRecipe.Version = "2.0";
        vm.SelectedRecipe.Description = "edited description";
        vm.SelectedRecipe.IsEnabled = false;
        vm.SelectedRecipe = vm.Recipes[1];
        vm.SelectedRecipe.Name = "第二个修改";
        Assert.Same(snapshot, runtime.Recipes);
        Assert.Equal(originalName, runtime.Recipes!.Recipes.First(r => r.Id == id).Name);
        (save ? vm.SaveCommand : vm.CancelCommand).Execute(null);
        Assert.Equal(save, closed);
        var published = runtime.Recipes!.Recipes.First(r => r.Id == id);
        Assert.Equal(save ? "修改配方" : originalName, published.Name);
        using var reopened = new RecipeParametersViewModel(service);
        Assert.Equal(save ? "修改配方" : originalName, reopened.Recipes[0].Name);
        Assert.Equal(4, reopened.Recipes[0].Parameters.Count);
        Assert.Equal(snapshot!.ActiveRecipeId, runtime.Recipes.ActiveRecipeId);
        if (save)
        {
            Assert.Equal("第二个修改", reopened.Recipes[1].Name);
            Assert.Equal("2.0", published.Version);
            Assert.False(published.IsEnabled);
        }
        else Assert.Equal(original, File.ReadAllText(service.ConfigPath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedSave_PreservesFileAndRuntime_AndAllowsRetry(bool device)
    {
        var runtime = new RuntimeParameterStore();
        var path = Path.Combine(_directory, "config.json");
        using var deviceVm = device ? new DeviceParametersViewModel(new BasicConfigService(path, runtime)) : null;
        using var recipeVm = device ? null : new RecipeParametersViewModel(new RecipeConfigService(path, runtime));
        var original = File.ReadAllText(path);
        var previousDevice = runtime.Device;
        var previousRecipes = runtime.Recipes;
        bool closed = false;
        if (device) { deviceVm!.DeviceCode = "RETRY"; deviceVm.CloseRequested += _ => closed = true; }
        else { recipeVm!.SelectedRecipe!.Name = "RETRY"; recipeVm.CloseRequested += _ => closed = true; }
        var command = device ? deviceVm!.SaveCommand : recipeVm!.SaveCommand;
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            command.Execute(null);
            Assert.False(closed);
            Assert.Same(previousDevice, runtime.Device);
            Assert.Same(previousRecipes, runtime.Recipes);
            Assert.Equal(original, File.ReadAllText(path));
        }
        command.Execute(null);
        Assert.True(closed);
        Assert.NotEqual(original, File.ReadAllText(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RevokedPermission_PreventsSavingDraft(bool device)
    {
        var users = new FakeUserService();
        users.Authenticate("admin", "123456");
        var runtime = new RuntimeParameterStore();
        var path = Path.Combine(_directory, "config.json");
        using var deviceVm = device ? new DeviceParametersViewModel(new BasicConfigService(path, runtime), users) : null;
        using var recipeVm = device ? null : new RecipeParametersViewModel(new RecipeConfigService(path, runtime), users);
        var original = File.ReadAllText(path);
        if (device) deviceVm!.DeviceCode = "NOT-ALLOWED";
        else recipeVm!.SelectedRecipe!.Name = "NOT-ALLOWED";
        users.SignOut();
        (device ? deviceVm!.SaveCommand : recipeVm!.SaveCommand).Execute(null);
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task WindowEditors_CommitLatestTextOrCancelWithoutSaving(bool device, bool save)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var runtime = new RuntimeParameterStore();
            var path = Path.Combine(_directory, "ui.json");
            System.Windows.Window window = device
                ? new BasicConfig.Views.DeviceParametersWindow(new BasicConfigService(path, runtime))
                : new RecipeConfig.Views.RecipeParametersWindow(new RecipeConfigService(path, runtime));
            try
            {
                Assert.Equal(System.Windows.WindowStyle.None, window.WindowStyle);
                Assert.Equal(System.Windows.ResizeMode.NoResize, window.ResizeMode);
                var content = (System.Windows.FrameworkElement)window.Content;
                content.Measure(new System.Windows.Size(900, 560));
                content.Arrange(new System.Windows.Rect(0, 0, 900, 560));
                content.UpdateLayout();
                var editor = Descendants(content).OfType<System.Windows.Controls.TextBox>()
                    .Single(box => box.Name == (device ? "DeviceCodeEditor" : "NameEditor"));
                var original = editor.Text;
                editor.Text = "LAST-KEYSTROKE";
                var button = (System.Windows.Controls.Button)window.FindName(save ? "SaveButton" : "CancelButton");
                Assert.True(button.Command.CanExecute(null));
                button.Command.Execute(null);
                // A new store simulates restoring committed data on the next application run.
                var restartedRuntime = new RuntimeParameterStore();
                string persisted;
                if (device)
                {
                    using var reopened = new DeviceParametersViewModel(new BasicConfigService(path, restartedRuntime));
                    persisted = reopened.DeviceCode;
                    Assert.Equal(persisted, restartedRuntime.Device!.Parameters.Single(p => p.Key == "DeviceCode").Value);
                }
                else
                {
                    using var reopened = new RecipeParametersViewModel(new RecipeConfigService(path, restartedRuntime));
                    persisted = reopened.Recipes[0].Name;
                    Assert.Equal(persisted, restartedRuntime.Recipes!.Recipes[0].Name);
                }
                Assert.Equal(save ? "LAST-KEYSTROKE" : original, persisted);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidRequiredField_DoesNotSaveOrClose(bool device)
    {
        var runtime = new RuntimeParameterStore();
        var path = Path.Combine(_directory, "invalid.json");
        using var deviceVm = device ? new DeviceParametersViewModel(new BasicConfigService(path, runtime)) : null;
        using var recipeVm = device ? null : new RecipeParametersViewModel(new RecipeConfigService(path, runtime));
        bool closed = false;
        var original = File.ReadAllText(path);
        if (device) { deviceVm!.DeviceCode = " "; deviceVm.CloseRequested += _ => closed = true; }
        else { recipeVm!.SelectedRecipe!.Name = " "; recipeVm.CloseRequested += _ => closed = true; }
        (device ? deviceVm!.SaveCommand : recipeVm!.SaveCommand).Execute(null);
        Assert.False(closed);
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosingWindowDirectly_DiscardsEdits(bool device)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var runtime = new RuntimeParameterStore();
            var path = Path.Combine(_directory, "close.json");
            System.Windows.Window window = device
                ? new BasicConfig.Views.DeviceParametersWindow(new BasicConfigService(path, runtime))
                : new RecipeConfig.Views.RecipeParametersWindow(new RecipeConfigService(path, runtime));
            var original = File.ReadAllText(path);
            var previousDevice = runtime.Device;
            var previousRecipes = runtime.Recipes;
            if (device) ((DeviceParametersViewModel)window.DataContext).StationName = "UNSAVED";
            else ((RecipeParametersViewModel)window.DataContext).SelectedRecipe!.Code = "UNSAVED";
            window.Close();
            Assert.Equal(original, File.ReadAllText(path));
            Assert.Same(previousDevice, runtime.Device);
            Assert.Same(previousRecipes, runtime.Recipes);
        });
    }

    [Fact]
    public void EmptyRecipeList_CannotSaveButCanCancel()
    {
        var service = new RecipeConfigService(Path.Combine(_directory, "empty.json"), new RuntimeParameterStore());
        service.Save(new RecipeConfig.Models.RecipeConfiguration());
        var original = File.ReadAllText(service.ConfigPath);
        using var vm = new RecipeParametersViewModel(service);
        bool? result = null;
        vm.CloseRequested += saved => result = saved;
        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.SaveCommand.Execute(null);
        Assert.Null(result);
        vm.CancelCommand.Execute(null);
        Assert.False(result);
        Assert.Equal(original, File.ReadAllText(service.ConfigPath));
    }

    [Fact]
    public void SavedActiveRecipeName_RefreshesMainSidebar()
    {
        var service = new RecipeConfigService(Path.Combine(_directory, "main-recipe.json"), new RuntimeParameterStore());
        using var main = new Main.ViewModels.MainViewModel("admin", new FakeUserService(), service);
        using var editor = new RecipeParametersViewModel(service);
        editor.SelectedRecipe!.Name = "NEW-ACTIVE-NAME";
        editor.SaveCommand.Execute(null);
        var notified = false;
        main.PropertyChanged += (_, e) => notified |= e.PropertyName == nameof(main.CurrentRecipeName);
        main.RefreshCurrentRecipeName(service);
        Assert.True(notified);
        Assert.Equal("NEW-ACTIVE-NAME", main.CurrentRecipeName);
    }

    private static IEnumerable<System.Windows.DependencyObject> Descendants(System.Windows.DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
