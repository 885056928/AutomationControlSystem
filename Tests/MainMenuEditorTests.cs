using System.IO;
using Common.Models;
using Common.Services;
using Tool.ViewModels;

namespace Tests;

public sealed class MainMenuEditorTests
{
    [Fact]
    public void Editor_LoadsTwoLevelsAddsMovesSavesAndCancels()
    {
        WithFile((path, toolPath) =>
        {
            var service = new AppMenuConfigService(path,AppMenuDefaults.CreateMain);
            var defaults=service.Load();defaults.Menus[0].Children.RemoveAt(0);service.Save(defaults);
            var original=File.ReadAllText(path);
            var vm=new MainMenuConfigViewModel(path,toolPath);vm.LoadCommand.Execute(null);
            Assert.Equal(3,vm.Menus.Count);Assert.Equal(4,vm.Menus[0].Children.Count);
            vm.Menus[0].Title="未保存";vm.CancelCommand.Execute(null);Assert.Equal("Menu_Home",vm.Menus[0].Title);Assert.Equal(original,File.ReadAllText(path));
            vm.AddPrimaryCommand.Execute(null);var group=vm.SelectedMenu!;group.Title="自定义分组";group.Name="Custom";
            vm.SelectedPage=vm.AvailablePages.Single(page => page.Name=="ProductInfo");vm.AddSecondaryCommand.Execute(null);
            Assert.Equal("ProductInfo",Assert.Single(group.Children).Name);
            var child=vm.SelectedMenu!;child.Title="产品页面";child.IsVisible=false;child.Remark="测试备注";
            vm.SelectedMenu=vm.Menus[1].Children[0];vm.TargetGroup=group;vm.MoveCommand.Execute(null);Assert.Equal(2,group.Children.Count);
            vm.SaveCommand.Execute(null);
            var saved=service.Load().Menus.Single(menu => menu.Name=="Custom");Assert.Equal("自定义分组",saved.Title);Assert.False(saved.Children[0].IsVisible);Assert.Equal("测试备注",saved.Children[0].Remark);
            vm.Menus[0].Title="再次修改";vm.CancelCommand.Execute(null);Assert.Equal("Menu_Home",vm.Menus[0].Title);Assert.Equal(4,vm.Menus.Count);
        });
    }
    [Fact]
    public void InvalidDraftAndFailedLoadPreserveFileAndWorkingDraft()
    {
        WithFile((path,toolPath) =>
        {
            new AppMenuConfigService(path,AppMenuDefaults.CreateMain).Load();var original=File.ReadAllText(path);
            var vm=new MainMenuConfigViewModel(path,toolPath);vm.LoadCommand.Execute(null);
            vm.Menus[0].Children[0].Name="Unknown";vm.SaveCommand.Execute(null);Assert.Contains("操作失败",vm.StatusMessage);Assert.Equal(original,File.ReadAllText(path));
            vm.ConfigPath=toolPath;vm.LoadCommand.Execute(null);Assert.Contains("操作失败",vm.StatusMessage);Assert.Equal("Unknown",vm.Menus[0].Children[0].Name);
            vm.CancelCommand.Execute(null);vm.Menus[0].IconData="invalid geometry";vm.SaveCommand.Execute(null);
            Assert.Contains("操作失败",vm.StatusMessage);Assert.Equal(original,File.ReadAllText(path));
            vm.CancelCommand.Execute(null);vm.Menus[0].Title="保存到已加载文件";vm.SaveCommand.Execute(null);
            Assert.Equal("保存到已加载文件",new AppMenuConfigService(path,AppMenuDefaults.CreateMain).Load().Menus[0].Title);Assert.False(File.Exists(toolPath));
        });
    }
    [Fact]
    public void EnteringPath_NotifiesLoadCommandAvailability()
    {
        var vm=new MainMenuConfigViewModel(string.Empty);var notifications=0;
        vm.LoadCommand.CanExecuteChanged += (_,_) => notifications++;
        Assert.False(vm.LoadCommand.CanExecute(null));
        vm.ConfigPath="Main/Config/App/AppMenuConfig.json";
        Assert.True(vm.LoadCommand.CanExecute(null));Assert.Equal(1,notifications);
    }
    [Fact]
    public void LoadingToolFile_ReplacesMainTreeAndSavesWithToolRules()
    {
        WithFile((path,toolPath) =>
        {
            new AppMenuConfigService(path,AppMenuDefaults.CreateMain).Load();
            var toolService=new AppMenuConfigService(toolPath);toolService.Save(new AppMenuConfig { Menus=[new AppMenuItem { Name="Database",Title="数据库" }] });
            var mainText=File.ReadAllText(path);
            var vm=new MainMenuConfigViewModel(path,toolPath);vm.LoadCommand.Execute(null);
            Assert.Equal(3,vm.Menus.Count);
            vm.ConfigPath=toolPath;vm.LoadCommand.Execute(null);
            Assert.Equal("Database",Assert.Single(vm.Menus).Name);
            vm.AddPrimaryCommand.Execute(null);
            Assert.Equal("MainMenuConfig",vm.SelectedMenu!.Name);
            vm.SelectedMenu.Title="配置维护";vm.SaveCommand.Execute(null);
            Assert.Equal("配置维护",toolService.Load().Menus[1].Title);Assert.Equal(mainText,File.ReadAllText(path));
            Assert.False(vm.AddSecondaryCommand.CanExecute(null));
            var copied=path+".tool.json";File.Copy(toolPath,copied);vm.ConfigPath=copied;vm.LoadCommand.Execute(null);
            Assert.Equal("Tool 菜单配置",vm.PageTitle);Assert.Equal(2,vm.Menus.Count);
            vm.Menus[0].Title="未保存的 Tool 标题";vm.CancelCommand.Execute(null);Assert.Equal("数据库",vm.Menus[0].Title);
            vm.ConfigPath=path;vm.LoadCommand.Execute(null);Assert.Equal(3,vm.Menus.Count);Assert.Equal("Main 菜单配置",vm.PageTitle);
        });
    }
    private static void WithFile(Action<string,string> action)
    {
        var root=Path.Combine(Path.GetTempPath(),"main-menu-editor-"+Guid.NewGuid().ToString("N"));
        try { action(Path.Combine(root,"Main","Config","App","AppMenuConfig.json"),Path.Combine(root,"Tool","Config","App","AppMenuConfig.json")); }
        finally { if(Directory.Exists(root)) Directory.Delete(root,true); }
    }
}
