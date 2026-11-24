using System.IO;
using Common.Models;
using Common.Services;
using Tool.ViewModels;

namespace Tests;

public sealed class ToolMenuConfigTests
{
    [Fact]
    public void MissingConfiguration_CreatesDefaultMenusInRequestedFile()
    {
        var root = Path.Combine(Path.GetTempPath(), $"tool-menus-{Guid.NewGuid():N}");
        try
        {
            var path = Path.Combine(root, "Config", "App", "AppMenuConfig.json");
            var service = new AppMenuConfigService(path);
            var config = service.Load();
            Assert.True(File.Exists(path));
            Assert.Equal(new[] { "Database", "MainMenuConfig", "IoConfig", "SolenoidValveConfig", "TeachPointConfig", "AxisConfig", "SpeedConfig" }, config.Menus.Select(menu => menu.Name));
            Assert.All(config.Menus, menu => Assert.True(menu.IsVisible));
            Assert.Equal(config.Menus[0].Title, service.Load().Menus[0].Title);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ConfiguredMenus_UseNamesAfterReorderingAndRespectVisibility()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), $"tool-menu-pages-{Guid.NewGuid():N}");
            try
            {
                var service = new AppMenuConfigService(Path.Combine(root, "AppMenuConfig.json"));
                service.Save(new AppMenuConfig
                {
                    Menus = [new AppMenuItem { Name = "Database", Title = "数据库维护", Remark = "测试备注" }]
                });
                using var vm = new ToolMainViewModel(service);
                Assert.Single(vm.MenuItems);
                Assert.Equal("数据库维护", vm.SelectedMenu!.Title);
                Assert.Equal("Database", vm.SelectedPageName);
                Assert.Equal("测试备注", vm.SelectedMenu.Remark);
                vm.SelectedMenu = new AppMenuItem { Name = "Database" };
                Assert.Equal("Database", vm.SelectedPageName);
                service.Save(new AppMenuConfig { Menus = [new AppMenuItem { Name = "Database", Title = "隐藏数据库", IsVisible = false }] });
                using var empty = new ToolMainViewModel(service);
                Assert.Empty(empty.MenuItems);
                Assert.Null(empty.SelectedMenu);
                Assert.Null(empty.SelectedPageName);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        });
    }

    [Fact]
    public async Task MenuOnlyStartup_DoesNotCreateOtherConfigurationFiles()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), $"tool-menu-only-{Guid.NewGuid():N}");
            try
            {
                var menuPath = Path.Combine(root, "Config", "App", "AppMenuConfig.json");
                using var vm = new ToolMainViewModel(new AppMenuConfigService(menuPath));
                Assert.Empty(vm.Database.Tables);
                Assert.Null(vm.Database.Rows);
                Assert.Equal("数据库", vm.SelectedMenu!.Title);
                Assert.Equal(new[] { menuPath }, Directory.GetFiles(root, "*", SearchOption.AllDirectories));
                Assert.Equal("AppMenuConfig.json", Path.GetFileName(new AppMenuConfigService().ConfigPath));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        });
    }

    [Fact]
    public void InvalidConfiguration_IsReportedAndNotOverwritten()
    {
        var root = Path.Combine(Path.GetTempPath(), $"tool-menu-invalid-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, "AppMenuConfig.json");
            File.WriteAllText(path, "{broken");
            var service = new AppMenuConfigService(path);
            Assert.Throws<IOException>(() => service.Load());
            Assert.Equal("{broken", File.ReadAllText(path));
            File.WriteAllText(path, "{\"menus\":[{\"name\":\"Unknown\",\"title\":\"未知\"}]}");
            Assert.Throws<InvalidDataException>(() => service.Load());
            Assert.Throws<InvalidDataException>(() => service.Save(new AppMenuConfig
            {
                Menus = [new AppMenuItem { Name = "Database", Title = "设备" },
                         new AppMenuItem { Name = "Database", Title = "重复" }]
            }));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
