using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Common.Mvvm;
using Common.Security;
using Main.ViewModels;
using Motion.Abstractions;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;
using Pages.ViewModels;
using Pages.Views;
using RunTimeData.Services;

namespace Tests;

/// <summary>通过离线模块与真实 WPF 绑定验证测试命令、互斥、日志及关闭，不调用控制卡。</summary>
public sealed class ModuleTestViewTests
{
    [Theory]
    [InlineData("IndustrialTheme.xaml", "#FF20262A", "#FFE9EDF0")]
    [InlineData("IndustrialLightTheme.xaml", "#FFFFFFFF", "#FF1B2226")]
    public async Task ModuleTree_InPageTemplateExpandsBranchesAndSelectsCorrectReel(string theme, string surface, string foreground)
    {
        await InWindow(async window =>
        {
            await using var modules = new ModuleCollection();
            var users = new FakeUserService();
            users.Authenticate("engineer", "123456");
            using var vm = new ModuleTestViewModel(modules, users, () => false);
            window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/" + theme, UriKind.Relative) });
            window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative) });
            var template = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(ModuleTestView), "ModuleTestPage") };
            var presenter = new ContentPresenter { Content = vm, ContentTemplate = template };
            window.Content = presenter;
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            window.UpdateLayout();
            var view = Assert.IsType<ModuleTestView>(VisualTreeHelper.GetChild(presenter, 0));
            var selector = Assert.Single(Descendants(view).OfType<TreeView>());
            Assert.Same(Brushes.Transparent, selector.Background);
            var panel = Assert.Single(Descendants(view).OfType<Border>(), border => border.Name == "ModuleListPanel");
            Assert.Equal(surface, Assert.IsType<SolidColorBrush>(panel.Background).Color.ToString());
            Assert.True(panel.CornerRadius.TopLeft > 0);
            var rootNode = Assert.IsType<ModuleTreeNode>(Assert.Single(selector.Items));
            Assert.Same(modules[ModuleNames.MainModule], rootNode.Module);
            var root = FindItem(selector, rootNode);
            Assert.Equal(foreground, Assert.IsType<SolidColorBrush>(root.Foreground).Color.ToString());
            Assert.True(root.IsSelected);
            Assert.True(root.IsExpanded);
            var chrome = (Border)root.Template.FindName("Chrome", root);
            Assert.Same(view.FindResource("AccentBrush"), chrome.BorderBrush);
            Assert.Equal(ScrollBarVisibility.Disabled, ScrollViewer.GetHorizontalScrollBarVisibility(selector));
            var tower = FindItem(root, rootNode.Children.Single(node => node.Module.Name == ModuleNames.MainTowerModule));
            Assert.False(tower.IsExpanded);
            tower.SetCurrentValue(TreeViewItem.IsExpandedProperty, true);
            window.UpdateLayout();
            var towerNode = (ModuleTreeNode)tower.DataContext;
            var firstReel = towerNode.Children.Single(node => node.Module.Name == ModuleNames.TableReelModule1);
            var secondReel = towerNode.Children.Single(node => node.Module.Name == ModuleNames.TableReelModule2);
            var firstDrop = firstReel.Children.Single(node => node.DisplayName == "DropModule");
            var secondDrop = secondReel.Children.Single(node => node.DisplayName == "DropModule");
            var secondReelItem = FindItem(tower, secondReel);
            secondReelItem.SetCurrentValue(TreeViewItem.IsExpandedProperty, true);
            window.UpdateLayout();
            FindItem(secondReelItem, secondDrop).SetCurrentValue(TreeViewItem.IsSelectedProperty, true);
            Assert.Same(modules["TableReelModule2.DropModule"], vm.SelectedModule);

            vm.SelectedModule = firstDrop.Module;
            window.UpdateLayout();
            Assert.True(firstReel.IsExpanded);
            Assert.Same(firstDrop, selector.SelectedItem);
            Assert.Same(modules["TableReelModule1.DropModule"], vm.SelectedModule);

            static TreeViewItem FindItem(ItemsControl parent, ModuleTreeNode node) =>
                Assert.IsType<TreeViewItem>(parent.ItemContainerGenerator.ContainerFromItem(node));
        });
    }

    [Theory]
    [InlineData("IndustrialTheme.xaml", 900, 680)]
    [InlineData("IndustrialLightTheme.xaml", 560, 510)]
    public async Task Page_SelectsRealModuleAndRunsStopsAndClearsLog(string theme, int width, int height)
    {
        await InWindow(async window =>
        {
            await using var modules = new ModuleCollection([new ModuleTestingTests.ControlledModule()]);
            var module = (ModuleTestingTests.ControlledModule)modules.Values.Single();
            module.Initialize();
            var users = new FakeUserService();
            Assert.True(users.Authenticate("engineer", "123456"));
            using var vm = new ModuleTestViewModel(modules, users, () => true);
            var view = new ModuleTestView { DataContext = vm };
            window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/" + theme, UriKind.Relative) });
            window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative) });
            view.Background = (Brush)window.FindResource("CanvasBrush");
            window.Width = width;
            window.Height = height;
            window.Content = view;
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            window.UpdateLayout();
            Assert.True(vm.IsActive);
            Assert.Same(module, Assert.Single(vm.Modules));
            var home = (Button)view.FindName("HomeTestButton");
            var rotation = (Button)view.FindName("RotationTestButton");
            var log = (TextBox)view.FindName("TestLogDisplay");
            var export = (Button)view.FindName("ExportLogButton");
            Assert.Same(vm.ExportLogCommand, export.Command);
            Assert.False(export.IsEnabled);
            Assert.True(home.IsEnabled);
            var run = Assert.IsType<AsyncRelayCommand>(vm.TestCommand).ExecuteAsync("Rotating");
            await ModuleTestingTests.Until(() => module.Calls > 0);
            Assert.True(vm.IsBusy);
            Assert.False(home.IsEnabled);
            Assert.True(vm.StopCommand.CanExecute(null));
            vm.StopCommand.Execute(null);
            await run.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(module.IsIdle);
            Assert.False(vm.IsBusy);
            Assert.Equal(2, vm.LogText.Split(Environment.NewLine).Length);
            module.Allow = true;
            await Assert.IsType<AsyncRelayCommand>(vm.TestCommand).ExecuteAsync("Homing");
            Assert.Equal(ModuleState.HomingCompleted, module.State);
            window.UpdateLayout();
            Assert.Equal(vm.LogText, log.Text);
            Assert.True(log.ActualHeight > 100, $"日志高度 {log.ActualHeight}，页面 {view.ActualWidth} × {view.ActualHeight}");
            Assert.True(log.ActualWidth > 200);
            Assert.True(rotation.TranslatePoint(new Point(rotation.ActualWidth, rotation.ActualHeight), view).X <= view.ActualWidth);
            Assert.True(rotation.TranslatePoint(new Point(), view).Y < log.TranslatePoint(new Point(), view).Y);
            var bitmap = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(Path.GetTempPath(), "module-test-" + theme + ".png"))) encoder.Save(file);
            Assert.True(export.IsEnabled);
            var exportPath = Path.GetTempFileName();
            try
            {
                await vm.ExportLogCommand.ExecuteAsync(exportPath);
                Assert.Equal(vm.LogText.Split(Environment.NewLine), await File.ReadAllLinesAsync(exportPath));
                Assert.Contains(exportPath, vm.ExportFeedback);
            }
            finally
            {
                File.Delete(exportPath);
            }
            vm.ClearLogCommand.Execute(null);
            Assert.Empty(vm.LogText);
            Assert.False(export.IsEnabled);
            window.Content = null;
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            Assert.False(vm.IsActive);
        });
    }

    [Fact]
    public async Task AccessAndOwnerReadiness_AreRecheckedAtExecution()
    {
        await InWindow(async _ =>
        {
            await using var modules = new ModuleCollection([new ModuleTestingTests.ControlledModule { Allow = true }]);
            var module = modules.Values.Single();
            module.Initialize();
            var users = new FakeUserService();
            var ready = true;
            using var vm = new ModuleTestViewModel(modules, users, () => ready);
            var command = Assert.IsType<AsyncRelayCommand>(vm.TestCommand);
            Assert.False(command.CanExecute("Homing"));
            await command.ExecuteAsync("Homing");
            Assert.Equal(0, module.HomeCompletionCount);
            Assert.True(users.Authenticate("engineer", "123456"));
            Assert.True(command.CanExecute("Homing"));
            ready = false;
            await command.ExecuteAsync("Homing");
            Assert.Equal(0, module.HomeCompletionCount);
            ready = true;
            await command.ExecuteAsync("Homing");
            Assert.Equal(1, module.HomeCompletionCount);
            Assert.False(command.CanExecute("Loading"));
            users.SignOut();
            Assert.False(command.CanExecute("Rotating"));
            Assert.False(PermissionCatalog.DefaultAllowed(Common.Models.UserRole.Operator, "ModuleTest"));
            Assert.True(PermissionCatalog.DefaultAllowed(Common.Models.UserRole.Administrator, "ModuleTest"));
        });
    }

    [Fact]
    public async Task Failure_IsShownWithOriginalCauseAndShutdownDoesNotRethrowHandledTestError()
    {
        await InWindow(async _ =>
        {
            var modules = new ModuleCollection([new ModuleTestingTests.ControlledModule { Failure = new InvalidOperationException("传感器未到位") }]);
            var module = modules.Values.Single();
            module.Initialize();
            var users = new FakeUserService();
            users.Authenticate("engineer", "123456");
            using var vm = new ModuleTestViewModel(modules, users, () => true);
            await Assert.IsType<AsyncRelayCommand>(vm.TestCommand).ExecuteAsync("Rotating").WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Contains("传感器未到位", vm.Feedback);
            Assert.Contains("ControlledModule", vm.Feedback);
            Assert.Contains("传感器未到位", vm.LogText);
            Assert.False(vm.IsBusy);
            Assert.True(vm.ActiveTask.IsCompletedSuccessfully);
            vm.BeginShutdown();
            Assert.False(vm.TestCommand.CanExecute("Homing"));
            Assert.NotNull(await Record.ExceptionAsync(async () => await modules.DisposeAsync()));
        });
    }

    [Fact]
    public async Task FailedParent_KeepsBusyUntilInFlightChildReturns()
    {
        await InWindow(async _ =>
        {
            using var release = new ManualResetEventSlim();
            var parent = new ModuleTestingTests.ParentModule();
            var modules = new ModuleCollection([parent]);
            var slow = parent.Add<ModuleTestingTests.ControlledModule>(modules);
            slow.Release = release;
            slow.Allow = true;
            var failed = parent.Add<FaultModule>(modules);
            parent.Initialize();
            var users = new FakeUserService();
            users.Authenticate("engineer", "123456");
            using var vm = new ModuleTestViewModel(modules, users, () => true);
            try
            {
                var task = Assert.IsType<AsyncRelayCommand>(vm.TestCommand).ExecuteAsync("Rotating");
                await ModuleTestingTests.Until(() => slow.Calls > 0);
                failed.Failure = new InvalidOperationException("工位故障");
                await ModuleTestingTests.Until(() => !parent.IsRunning);
                Assert.True(vm.IsBusy);
                Assert.False(task.IsCompleted);
                vm.SelectedModule = slow;
                Assert.Same(parent, vm.SelectedModule);
                release.Set();
                await task.WaitAsync(TimeSpan.FromSeconds(3));
                Assert.False(vm.IsBusy);
                Assert.True(slow.IsIdle);
                Assert.Contains("工位故障", vm.Feedback);
            }
            finally
            {
                release.Set();
                Assert.NotNull(await Record.ExceptionAsync(async () => await modules.DisposeAsync()));
            }
        });
    }

    public sealed class FaultModule : ModuleTestingTests.ControlledModule { }

    [Fact]
    public async Task Shutdown_CancelsActiveModuleTestBeforeReleasingController()
    {
        await InWindow(async _ =>
        {
            var users = new FakeUserService();
            users.Authenticate("engineer", "123456");
            using var vm = new MainViewModel("engineer", users, null, null, null,
                new MotionControlManager(new ConfiguredMotionControllerTests.RecordingController("Offline"), new RuntimeDataStore()));
            await vm.InitializeMotionAsync();
            var task = Assert.IsType<AsyncRelayCommand>(vm.ModuleTest.TestCommand).ExecuteAsync("Homing");
            Assert.True(vm.ModuleTest.IsBusy);
            await vm.ShutdownMotionAsync().WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(task.IsCompletedSuccessfully);
            Assert.All(vm.Modules.Values, module => Assert.False(module.IsRunning));
            Assert.False(vm.ModuleTest.TestCommand.CanExecute("Homing"));
        });
    }

    [Fact]
    public async Task MainPage_MutuallyExcludesProductionResetAndModuleTests_WithoutGrantingResetQualification()
    {
        await InWindow(async _ =>
        {
            var users = new FakeUserService();
            users.Authenticate("engineer", "123456");
            using var vm = new MainViewModel("engineer", users, null, null, null,
                new MotionControlManager(new ConfiguredMotionControllerTests.RecordingController("Offline"), new RuntimeDataStore()));
            try
            {
                await vm.InitializeMotionAsync();
                Assert.Contains(vm.MenuItems.SelectMany(menu => menu.SubMenuItems), menu => menu.PageKey == "ModuleTest");
                var test = Assert.IsType<AsyncRelayCommand>(vm.ModuleTest.TestCommand);
                var production = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand);
                Assert.Same(vm.Modules[ModuleNames.MainModule], vm.ModuleTest.SelectedModule);
                var home = test.ExecuteAsync("Homing");
                Assert.True(vm.ModuleTest.IsBusy);
                Assert.False(production.CanExecute("Reset"));
                Assert.False(production.CanExecute("Start"));
                await home.WaitAsync(TimeSpan.FromSeconds(8));
                Assert.False(production.CanExecute("Start"));
                await MainResetTestHelper.CompleteResetAsync(vm);
                Assert.True(production.CanExecute("Start"));
                await production.ExecuteAsync("Start");
                Assert.True(vm.IsRunActive);
                Assert.False(test.CanExecute("Rotating"));
                await production.ExecuteAsync("Start");
                Assert.True(((MainModule)vm.Modules[ModuleNames.MainModule]).IsRunPaused);
                Assert.False(test.CanExecute("Homing"));
            }
            finally
            {
                await vm.ShutdownMotionAsync();
            }
        });
    }

    internal static Task InWindow(Func<Window, Task> action)
    {
        return StaTestRunner.RunAsync(() =>
        {
            Exception? failure = null;
            var window = new Window { Width = 600, Height = 400, ShowInTaskbar = false };
            window.Loaded += async (_, _) =>
            {
                try
                {
                    await action(window);
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    window.Close();
                }
            };
            window.ShowDialog();
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
