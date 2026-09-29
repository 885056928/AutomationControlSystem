using System.IO;
using BasicConfig.Services;
using Common.Services;
using RecipeConfig.Services;
using RunTimeData.Services;

namespace Tests;

public sealed class PathManagementTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"path-management-{Guid.NewGuid():N}");

    private AppConfigService CreateConfig()
    {
        var app = new AppConfigService(Path.Combine(_root, "bootstrap.json"));
        app.Current.MachineConfigPath = Path.Combine(_root, "machine.json");
        app.Current.RecipeConfigPath = Path.Combine(_root, "recipe.json");
        app.Current.LogDirectory = Path.Combine(_root, "logs");
        app.Save();
        return app;
    }

    [Fact]
    public void SavePaths_MigratesValuesAndExistingServicesFollowNewPathsAcrossRestart()
    {
        var app = CreateConfig();
        var machine = new BasicConfigService(appConfig: app, runtime: new RuntimeParameterStore());
        var recipe = new RecipeConfigService(appConfig: app, runtime: new RuntimeParameterStore());
        var device = machine.Load();
        device.Parameters[0].Value = "MIGRATED";
        machine.Save(device);
        var recipes = recipe.Load();
        var activeId = recipes.ActiveRecipeId;
        var oldMachine = machine.ConfigPath;
        var newApp = Path.Combine(_root, "new", "SystemConfig.json");
        var newMachine = Path.Combine(_root, "new", "Machine.json");
        var newRecipe = Path.Combine(_root, "new", "Recipe.json");
        app.SavePaths(newApp, newMachine, newRecipe, Path.Combine(_root, "new", "Logs"));
        Assert.Equal(newApp, app.ConfigPath);
        Assert.Equal(newMachine, machine.ConfigPath);
        Assert.Equal("MIGRATED", machine.Load().Parameters[0].Value);
        Assert.Equal(activeId, recipe.Load().ActiveRecipeId);
        Assert.True(File.Exists(oldMachine));
        app.SetTheme(true);
        var reopened = new AppConfigService(Path.Combine(_root, "bootstrap.json"));
        Assert.Equal(newApp, reopened.ConfigPath);
        Assert.Equal(newMachine, reopened.MachineConfigPath);
        Assert.Equal(newRecipe, reopened.RecipeConfigPath);
        Assert.Equal("Light", reopened.Current.Theme);
    }

    [Fact]
    public void OccupiedDestination_PreservesConfigurationAndOriginalFiles()
    {
        var app = CreateConfig();
        new BasicConfigService(appConfig: app).Load();
        new RecipeConfigService(appConfig: app).Load();
        var original = File.ReadAllText(app.ConfigPath);
        var occupied = Path.Combine(_root, "occupied.json");
        File.WriteAllText(occupied, "do not replace");
        Assert.Throws<IOException>(() => app.SavePaths(app.ConfigPath, occupied, app.RecipeConfigPath, app.Current.LogDirectory));
        Assert.Equal(original, File.ReadAllText(app.ConfigPath));
        Assert.Equal("do not replace", File.ReadAllText(occupied));
    }

    [Fact]
    public void FailedBootstrapUpdate_RollsBackNewCopiesAndActivePaths()
    {
        var app = CreateConfig();
        new BasicConfigService(appConfig: app).Load();
        new RecipeConfigService(appConfig: app).Load();
        var originalPath = app.ConfigPath;
        var newApp = Path.Combine(_root, "new-app.json");
        var newMachine = Path.Combine(_root, "new-machine.json");
        using var locked = new FileStream(originalPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var error = Record.Exception(() => app.SavePaths(newApp, newMachine, app.RecipeConfigPath, app.Current.LogDirectory));
        Assert.True(error is IOException or UnauthorizedAccessException);
        Assert.Equal(originalPath, app.ConfigPath);
        Assert.False(File.Exists(newApp));
        Assert.False(File.Exists(newMachine));
    }

    [Fact]
    public void CancelAndRevokedPermission_DoNotPersistDrafts()
    {
        var app = CreateConfig();
        var users = new FakeUserService();
        users.Authenticate("admin", "123456");
        using var vm = new Pages.ViewModels.PathManagementViewModel(app, users);
        var original = File.ReadAllText(app.ConfigPath);
        vm.MachinePath = Path.Combine(_root, "draft.json");
        vm.CancelCommand.Execute(null);
        Assert.Equal(app.MachineConfigPath, vm.MachinePath);
        vm.MachinePath = Path.Combine(_root, "draft.json");
        users.SignOut();
        vm.SaveCommand.Execute(null);
        Assert.Equal(original, File.ReadAllText(app.ConfigPath));
        Assert.False(File.Exists(Path.Combine(_root, "draft.json")));
    }

    [Fact]
    public void PathPage_SwitchesLogging_AndLogSettingsDoNotRestoreOldDirectory()
    {
        var app = CreateConfig();
        var users = new FakeUserService();
        users.Authenticate("admin", "123456");
        using var logs = new Common.Logging.SerilogLogService(new Common.Logging.LogStorageOptions(app.Current.LogDirectory, 30, 1024));
        using var logPage = new Pages.ViewModels.LogManagementViewModel(logs, app, users);
        using var pathPage = new Pages.ViewModels.PathManagementViewModel(app, users, logs);
        var nextDirectory = Path.Combine(_root, "new-logs");
        pathPage.LogPath = nextDirectory;
        pathPage.SaveCommand.Execute(null);
        Assert.Equal(nextDirectory, logs.LogRootDirectory);
        Assert.Equal(nextDirectory, app.Current.LogDirectory);
        logPage.LogRetentionDays = 10;
        logPage.SaveSettingsCommand.Execute(null);
        Assert.Equal(nextDirectory, logs.LogRootDirectory);
        Assert.Equal(nextDirectory, app.Current.LogDirectory);
        Assert.Equal(10, app.Current.LogRetentionDays);
    }

    [Fact]
    public void LogDirectory_CannotContainOldOrNewConfigurationFiles()
    {
        var app = CreateConfig();
        Assert.Throws<ArgumentException>(() => app.SavePaths(
            Path.Combine(_root, "new", "app.json"), Path.Combine(_root, "new", "machine.json"),
            Path.Combine(_root, "new", "recipe.json"), _root));
    }

    [Fact]
    public void RelocatingTwiceAndReturningToDefault_KeepsStartupLocatorCorrect()
    {
        var app = CreateConfig();
        var originalPath = app.ConfigPath;
        foreach (var next in new[] { Path.Combine(_root, "one.json"), Path.Combine(_root, "two.json"), originalPath })
        {
            app.SavePaths(next, app.MachineConfigPath, app.RecipeConfigPath, app.Current.LogDirectory);
            app = new AppConfigService(originalPath);
            Assert.Equal(next, app.ConfigPath);
        }
    }

    [Fact]
    public void LogDirectory_CannotCoverOnlyOldConfigurationOrDriveRoot()
    {
        var app = CreateConfig();
        app.Current.MachineConfigPath = Path.Combine(_root, "old", "20200101", "machine.json");
        app.Save();
        Assert.Throws<ArgumentException>(() => app.ValidatePaths(
            Path.Combine(_root, "new", "app.json"), Path.Combine(_root, "new", "machine.json"),
            Path.Combine(_root, "new", "recipe.json"), Path.Combine(_root, "old")));
        Assert.Throws<ArgumentException>(() => app.ValidatePaths(
            app.ConfigPath, app.MachineConfigPath, app.RecipeConfigPath, Path.GetPathRoot(app.ConfigPath)!));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
