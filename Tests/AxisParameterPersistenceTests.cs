using System.IO;
using BasicConfig.Services;
using BasicConfig.Models;
using Motion.Services;
using Pages.ViewModels;
using RunTimeData.Services;

namespace Tests;

public sealed class AxisParameterPersistenceTests
{
    [Fact]
    public async Task ParameterFields_RemainVisibleWithoutSelectionOrWhenFileIsDamaged()
    {
        using var files = new AxisControlConfigFixture();
        var users = new FakeUserService();
        users.Authenticate("engineer", "123456");
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), users, null);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            AssertFields(vm);
            Assert.False(vm.CanEditParameters);
            var path = Path.Combine(files.Directory, "AxisSpeed", "YSpeed.json");
            File.WriteAllText(path, "broken");
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "Y");
            AssertFields(vm);
            Assert.False(vm.CanEditParameters);
            Assert.NotEmpty(vm.SpeedConfigurationMessage);
            Assert.Equal("broken", File.ReadAllText(path));
        }
        finally
        {
            await session.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("Home")]
    [InlineData("Relative")]
    [InlineData("Absolute")]
    [InlineData("Jog")]
    [InlineData("Reciprocating")]
    public async Task SaveCurrentTab_PersistsCompleteCurveAndReloadsWithoutConnecting(string key)
    {
        using var files = new AxisControlConfigFixture();
        var service = new AxisSpeedConfigService(files.Directory);
        var users = new FakeUserService();
        users.Authenticate("engineer", "123456");
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), users, null);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            var axis = files.Service.Load().Single(item => item.AxisName == "X");
            var otherFile = service.GetConfigPath("Y");
            var otherText = File.ReadAllText(otherFile);
            var original = File.ReadAllText(service.GetConfigPath("X"));
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(item => item.AxisName == "X");
            var tab = Tab(vm, key);
            foreach (var field in tab.Parameters.Where(item => !item.IsBoolean)) field.Value = "12";
            if (key == "Home") tab.Parameters.Single(item => item.Key == "ClearPositionAfterHome").BooleanValue = false;
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath("X")));
            Assert.True(vm.SaveSpeedParametersCommand.CanExecute(key));
            vm.SaveSpeedParametersCommand.Execute(key);
            Assert.False(session.IsConnected);
            var saved = service.Load(axis, readOnly: true);
            if (key == "Home")
            {
                Assert.Equal(12, saved.Home.Mode);
                Assert.Equal(12m, saved.Home.SearchVelocity);
                Assert.Equal(12m, saved.Home.CrawlVelocity);
                Assert.Equal(12m, saved.Home.Acceleration);
                Assert.Equal(12m, saved.Home.Jerk);
                Assert.Equal(12m, saved.Home.Offset);
                Assert.False(saved.Home.ClearPositionAfterHome);
            }
            else
            {
                var motion = key switch { "Relative" => saved.Relative, "Absolute" => saved.Absolute, "Jog" => saved.Jog!, _ => saved.Reciprocating! };
                Assert.Equal(new decimal?[] { 12, 12, 12, 12, 12, 12, 12 }, new[] { motion.Velocity, motion.StartVelocity, motion.StopVelocity, motion.Acceleration, motion.Deceleration, motion.AccelerationJerk, motion.DecelerationJerk });
                if (key == "Jog") Assert.Equal(12m, saved.JogVelocity);
            }
            if (key != "Absolute") Assert.Equal(9m, saved.Absolute.Velocity);
            if (key != "Relative") Assert.Equal(7m, saved.Relative.Velocity);
            Assert.Equal(100m, saved.Velocity.Velocity);
            Assert.Equal(otherText, File.ReadAllText(otherFile));
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(item => item.AxisName == "Y");
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(item => item.AxisName == "X");
            Assert.Equal("12", Tab(vm, key).Parameters.First(item => !item.IsBoolean).Value);
            Assert.Contains(service.GetConfigPath("X"), vm.LogText);
        }
        finally
        {
            await session.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Save_RejectsInvalidInputExternalChangeAndUnauthorizedUser_AndCreatesMissingFileOnlyOnSave()
    {
        using var files = new AxisControlConfigFixture();
        var service = new AxisSpeedConfigService(files.Directory);
        var users = new FakeUserService();
        users.Authenticate("engineer", "123456");
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), users, null);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(item => item.AxisName == "X");
            var path = service.GetConfigPath("X");
            var original = File.ReadAllText(path);
            var field = vm.AbsoluteMotion.Parameters.Single(item => item.Key == "Acceleration");
            field.Value = "bad";
            vm.SaveSpeedParametersCommand.Execute("Absolute");
            Assert.Equal(original, File.ReadAllText(path));
            Assert.Equal("bad", field.Value);
            field.Value = "10";
            File.AppendAllText(path, " ");
            vm.SaveSpeedParametersCommand.Execute("Absolute");
            Assert.Equal(original + " ", File.ReadAllText(path));
            Assert.NotEmpty(vm.ParameterSaveMessage);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(item => item.AxisName == "Unmapped");
            path = service.GetConfigPath("Unmapped");
            Assert.False(File.Exists(path));
            users.SignOut();
            vm.SaveSpeedParametersCommand.Execute("Relative");
            Assert.False(File.Exists(path));
            users.Authenticate("engineer", "123456");
            vm.SaveSpeedParametersCommand.Execute("Relative");
            Assert.True(File.Exists(path));
            Assert.False(session.IsConnected);
        }
        finally
        {
            await session.ShutdownAsync();
        }
    }

    [Fact]
    public void ToolSave_PreservesIndependentCurves_AndSynchronizesLegacyJogVelocity()
    {
        using var files = new AxisControlConfigFixture();
        var service = new AxisSpeedConfigService(files.Directory);
        var axis = files.Service.Load().Single(item => item.AxisName == "X");
        var speed = service.Load(axis);
        speed.Jog = new AxisMotionConfiguration { Velocity = 3, Acceleration = 55 };
        speed.JogVelocity = 3;
        speed.Reciprocating = new AxisMotionConfiguration { Velocity = 6, Deceleration = 77 };
        service.Save(speed);
        var tool = new Tool.ViewModels.SpeedConfigViewModel(files.Directory);
        tool.LoadCommand.Execute(null);
        tool.EditCommand.Execute(null);
        tool.Fields.Single(item => item.Key == "JogVelocity").Value = "8";
        tool.SaveCommand.Execute(null);
        Assert.False(tool.IsEditing);
        var saved = service.Load(axis, readOnly: true);
        Assert.Equal(8m, saved.Jog!.Velocity);
        Assert.Equal(55m, saved.Jog.Acceleration);
        Assert.Equal(6m, saved.Reciprocating!.Velocity);
        Assert.Equal(77m, saved.Reciprocating.Deceleration);
    }

    [Fact]
    public async Task JogKeepsParameterFieldsVisible_ButCannotSaveUntilMotionStops()
    {
        using var files = new AxisControlConfigFixture();
        var users = new FakeUserService();
        users.Authenticate("engineer", "123456");
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), users, null);
        using var vm = new AxisControlViewModel(session, files.Service);
        try
        {
            await vm.ConnectCommand.ExecuteAsync(null);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(item => item.AxisName == "X");
            await vm.EnableCommand.ExecuteAsync(null);
            var path = vm.SpeedConfigPath;
            var original = File.ReadAllText(path);
            vm.StartJogCommand.Execute("Positive");
            Assert.True(vm.IsManualRunActive);
            AssertFields(vm);
            Assert.False(vm.CanEditParameters);
            Assert.False(vm.SaveSpeedParametersCommand.CanExecute("Jog"));
            vm.SaveSpeedParametersCommand.Execute("Jog");
            Assert.Equal(original, File.ReadAllText(path));
            vm.StopJogCommand.Execute(null);
            await vm.ManualMotionTask.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(vm.SaveSpeedParametersCommand.CanExecute("Jog"));
        }
        finally
        {
            await session.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData("IndustrialTheme.xaml")]
    [InlineData("IndustrialLightTheme.xaml")]
    public async Task AllTabForms_RenderSevenFieldsAndSaveEntry_BeforeAndAfterAxisSelection(string theme)
    {
        await ModuleTestViewTests.InWindow(async window =>
        {
            using var files = new AxisControlConfigFixture();
            var users = new FakeUserService();
            users.Authenticate("engineer", "123456");
            var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), users, null);
            using var vm = new AxisControlViewModel(session, files.Service);
            try
            {
                window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/" + theme, UriKind.Relative) });
                window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative) });
                var view = new Pages.Views.AxisControlView { DataContext = vm };
                window.Content = view;
                window.Width = 1120;
                window.Height = 850;
                var tabs = (System.Windows.Controls.TabControl)view.FindName("AxisMotionTabs");
                var keys = new[] { "Home", "Relative", "Absolute", "Jog", "Reciprocating" };
                foreach (var selectAxis in new[] { false, true })
                {
                    if (selectAxis) vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(item => item.AxisName == "X");
                    for (var index = 0; index < keys.Length; index++)
                    {
                        tabs.SelectedIndex = index;
                        await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                        window.UpdateLayout();
                        var form = Descendants(tabs).OfType<System.Windows.Controls.ItemsControl>()
                            .Single(item => ReferenceEquals(item.ItemsSource, Tab(vm, keys[index]).Parameters));
                        Assert.Equal(7, form.Items.Count);
                        Assert.True(form.ActualHeight > 0);
                        Assert.Equal(selectAxis, form.IsEnabled);
                        var save = (System.Windows.Controls.Button)view.FindName("Save" + keys[index] + "SpeedButton");
                        Assert.Same(vm.SaveSpeedParametersCommand, save.Command);
                        Assert.Equal(keys[index], save.CommandParameter);
                        Assert.Equal(selectAxis, save.IsEnabled);
                    }
                }
            }
            finally
            {
                await session.ShutdownAsync();
            }
        });
    }

    private static IEnumerable<System.Windows.DependencyObject> Descendants(System.Windows.DependencyObject root)
    {
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static AxisMotionTabViewModel Tab(AxisControlViewModel vm, string key)
        => new[] { vm.HomeMotion, vm.RelativeMotion, vm.AbsoluteMotion, vm.JogMotion, vm.ReciprocatingMotion }.Single(item => item.Key == key);

    private static void AssertFields(AxisControlViewModel vm)
    {
        foreach (var tab in new[] { vm.HomeMotion, vm.RelativeMotion, vm.AbsoluteMotion, vm.JogMotion, vm.ReciprocatingMotion })
            Assert.Equal(7, tab.Parameters.Count);
    }
}
