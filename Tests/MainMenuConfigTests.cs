using System.IO;
using Common.Models;
using Common.Services;
using Main.ViewModels;

namespace Tests;

public sealed class MainMenuConfigTests
{
    [Fact]
    public async Task EmptyGroups_DoNotCreateUnavailablePages()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), $"main-empty-menu-{Guid.NewGuid():N}");
            try
            {
                var service = new AppMenuConfigService(Path.Combine(root, "AppMenuConfig.json"), AppMenuDefaults.CreateMain);
                var config = service.Load();
                foreach (var group in config.Menus) group.Children.Clear();
                service.Save(config);
                using var vm = new MainViewModel("operator", new FakeUserService(), null, null, null, menuConfigService: service);
                Assert.Empty(vm.MenuItems);
                Assert.Null(vm.SelectedMenuItem);
                Assert.Null(vm.SelectedSubMenuItem);
                Assert.False(vm.HasAvailablePages);
                Assert.True(vm.ShutdownMotionAsync().IsCompletedSuccessfully);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        });
    }

    [Fact]
    public async Task Main_UsesConfiguredOrderTitlesVisibilityAndPermissions()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), $"main-menu-{Guid.NewGuid():N}");
            try
            {
                var service = new AppMenuConfigService(Path.Combine(root, "AppMenuConfig.json"), AppMenuDefaults.CreateMain);
                var config = service.Load();
                var home = config.Menus.Single(menu => menu.Name == "Home");
                home.Title = "自定义首页";
                home.Children.Single(menu => menu.Name == "ProductInfo").IsVisible = false;
                config.Menus.Single(menu => menu.Name == "MotionControl").IsVisible = false;
                config.Menus.Reverse();
                service.Save(config);
                var users = new FakeUserService();
                using var vm = new MainViewModel("operator", users, null, null, null, menuConfigService: service);
                Assert.Equal("SystemSettings", vm.MenuItems[0].Name);
                Assert.DoesNotContain(vm.MenuItems, menu => menu.Name == "MotionControl");
                var configuredHome = vm.MenuItems.Single(menu => menu.Name == "Home");
                Assert.Equal("自定义首页", configuredHome.Title);
                Assert.DoesNotContain(configuredHome.SubMenuItems, menu => menu.PageKey == "ProductInfo");
                Assert.DoesNotContain(vm.MenuItems.SelectMany(menu => menu.SubMenuItems), menu => menu.PageKey == "PermissionManagement");
                users.SignOut();
                vm.RefreshAccess();
                Assert.Empty(vm.MenuItems);
                Assert.Null(vm.SelectedSubMenuItem);
                Assert.True(vm.ShutdownMotionAsync().IsCompletedSuccessfully);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        });
    }

}
