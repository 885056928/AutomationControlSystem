using BasicConfig.Models;
using BasicConfig.Services;
using Language.Services;
using Motion.Services;
using Pages.ViewModels;
using RunTimeData.Models;
using RunTimeData.Services;
using System.IO;

namespace Tests;

public sealed class IoControlConfigurationTests
{
    [Fact]
    public async Task Configuration_DrivesMetadataAndBlocksUnmappedOrDisabledOutputs()
    {
        using var config = new IoControlConfigFixture();
        config.Service.SaveInputs([new() { Id = "DI0", Name = "DI_Start", Description = "启动输入", Group = "Main", Tube = "1-DI0", Reverse = true }]);
        config.Service.SaveOutputs([
            new() { Id = "DO0", Name = "DO_Light", Description = "启动灯", Group = "Main", Tube = "1-DO0", Reverse = true },
            new() { Id = "DO1", Name = "Disabled", IsEnabled = false },
            new() { Id = "Q9999.00", Name = "Unmapped" }
        ]);
        var controller = new SimulationMotionController();
        var session = new MotionControlSessionViewModel(new MotionControlManager(controller, new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new IoControlViewModel(session, config.Service);
            Assert.Single(vm.Inputs);
            Assert.Equal(3, vm.Outputs.Count);
            Assert.Equal("启动输入", vm.Inputs[0].Configuration.Description);
            Assert.Equal("1-DI0", vm.Inputs[0].Configuration.Tube);
            Assert.Null(vm.Inputs[0].Value);
            await vm.ConnectCommand.ExecuteAsync(null);
            Assert.True(vm.Inputs[0].Value);
            Assert.True(vm.SelectedOutput!.Value);
            await vm.SetOutputOffCommand.ExecuteAsync(null);
            Assert.False(vm.SelectedOutput!.Value);
            Assert.True((await controller.ReadDigitalIoAsync()).Points.Single(p => p.PointId == "DO0").Value);
            vm.SelectedOutput = vm.Outputs[1];
            Assert.False(vm.SetOutputOnCommand.CanExecute(null));
            vm.SelectedOutput = vm.Outputs[2];
            Assert.Null(vm.SelectedOutput.Value);
            Assert.False(vm.SelectedOutput.IsMapped);
            Assert.False(vm.SetOutputOnCommand.CanExecute(null));
            // 方向必须同时匹配，不能把输入同名地址作为输出控制。
            config.Service.SaveOutputs([new() { Id = "DI0", Name = "WrongDirection" }]);
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Single(vm.Outputs);
            Assert.False(vm.SelectedOutput!.IsMapped);
            Assert.False(vm.SetOutputOnCommand.CanExecute(null));
            File.WriteAllText(config.Service.OutputConfigPath, "invalid");
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Empty(vm.Outputs);
            Assert.NotEmpty(vm.ConfigurationMessage);
            Assert.False(vm.SetOutputOnCommand.CanExecute(null));
            Assert.Equal("invalid", File.ReadAllText(config.Service.OutputConfigPath));
            Assert.Contains(vm.ConfigurationMessage, vm.LogText);
            Assert.Contains(LanguageManager.GetString("Motion_LogRejected"), vm.LogText);
        }
        finally { await session.ShutdownAsync(); }
    }

    [Fact]
    public async Task RowToggle_WritesClickedOutputAndUsesConfirmedState()
    {
        using var config = new IoControlConfigFixture();
        config.Service.SaveOutputs([
            new() { Id = "DO0", Name = "Reversed", Reverse = true },
            new() { Id = "DO1", Name = "Normal" },
            new() { Id = "DO2", Name = "Disabled", IsEnabled = false },
            new() { Id = "Q9999.00", Name = "Unmapped" }
        ]);
        var users = new FakeUserService();
        var controller = new SimulationMotionController();
        var session = new MotionControlSessionViewModel(new MotionControlManager(controller, new RuntimeDataStore()), users, null);
        try
        {
            using var vm = new IoControlViewModel(session, config.Service);
            Assert.False(vm.ToggleOutputCommand.CanExecute(vm.Outputs[0]));
            Assert.False(vm.ClearLogsCommand.CanExecute(null));
            Assert.False(vm.ExportLogsCommand.CanExecute(null));
            await vm.ConnectCommand.ExecuteAsync(null);
            Assert.True(vm.Inputs[0].Value == false);
            Assert.False(vm.ToggleOutputCommand.CanExecute(vm.Inputs[0]));
            Assert.False(vm.ToggleOutputCommand.CanExecute(vm.Outputs[2]));
            Assert.False(vm.ToggleOutputCommand.CanExecute(vm.Outputs[3]));
            await vm.ToggleOutputCommand.ExecuteAsync(vm.Outputs[1]);
            Assert.True(vm.Outputs[1].Value);
            Assert.True(vm.Outputs[0].Value);
            await vm.ToggleOutputCommand.ExecuteAsync(vm.Outputs[1]);
            Assert.False(vm.Outputs[1].Value);
            await vm.ToggleOutputCommand.ExecuteAsync(vm.Outputs[0]);
            Assert.False(vm.Outputs[0].Value);
            Assert.True((await controller.ReadDigitalIoAsync()).Points.Single(point => point.PointId == "DO0").Value);
            var lines = vm.LogText.Split(Environment.NewLine);
            var on = LanguageManager.GetString("Motion_On");
            var off = LanguageManager.GetString("Motion_Off");
            Assert.Equal(6, lines.Length);
            Assert.Contains("[DO1]", lines[0]);
            Assert.Contains($"{off} → {on}", lines[0]);
            Assert.Contains($"{LanguageManager.GetString("Motion_LogSuccess")} {on}", lines[1]);
            Assert.Contains("[DO0]", lines[4]);
            Assert.Contains($"{on} → {off}", lines[4]);
            Assert.Contains($"{LanguageManager.GetString("Motion_LogSuccess")} {off}", lines[5]);
            var directory = Path.GetDirectoryName(config.Service.OutputConfigPath)!;
            var path = Path.Combine(directory, "IoLog.txt");
            await vm.ExportLogsCommand.ExecuteAsync(path);
            Assert.Equal(lines, await File.ReadAllLinesAsync(path));
            await vm.ExportLogsCommand.ExecuteAsync(directory);
            Assert.StartsWith(LanguageManager.GetString("Motion_LogExportFailed"), vm.LogFeedback);
            Assert.Equal(string.Join(Environment.NewLine, lines), vm.LogText);
            vm.SearchText = "DO";
            vm.ClearLogsCommand.Execute(null);
            Assert.Equal("DO", vm.SearchText);
            Assert.Empty(vm.LogText);
            Assert.False(vm.ExportLogsCommand.CanExecute(null));
            await vm.EmergencyStopCommand.ExecuteAsync(null);
            Assert.False(vm.ToggleOutputCommand.CanExecute(vm.Outputs[1]));
            users.SignOut();
            Assert.False(vm.ToggleOutputCommand.CanExecute(vm.Outputs[1]));
            await vm.ToggleOutputCommand.ExecuteAsync(vm.Outputs[1]);
            Assert.False(vm.Outputs[1].Value);
        }
        finally { await session.ShutdownAsync(); }
    }

    [Fact]
    public async Task Page_RendersAllConfiguredPointsAndMetadata()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "Main", "Config"))) root = root.Parent;
            Assert.NotNull(root);
            var service = new IoConfigService(Path.Combine(root.FullName, "Main", "Config", "Machine"));
            var configuredInputs = service.LoadInputs();
            var configuredOutputs = service.LoadOutputs();
            var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
            using var vm = new IoControlViewModel(session, service);
            var view = new Pages.Views.IoControlView { DataContext = vm };
            var window = new System.Windows.Window { Content = view, Width = 1000, Height = 720, Opacity = 0, ShowInTaskbar = false };
            window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative) });
            window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative) });
            Exception? error = null;
            window.Loaded += (_, _) =>
            {
                try
                {
                    var lists = VisualChildren(view).OfType<System.Windows.Controls.DataGrid>().ToArray();
                    Assert.Equal(2, lists.Length);
                    var log = Assert.IsType<System.Windows.Controls.TextBox>(view.FindName("IoLogDisplay"));
                    Assert.True(log.IsReadOnly);
                    Assert.True(log.TranslatePoint(new System.Windows.Point(), view).Y > lists[0].TranslatePoint(new System.Windows.Point(), view).Y + lists[0].ActualHeight);
                    var clearSearch = VisualChildren(view).OfType<System.Windows.Controls.Button>().Single(button => button.Command == vm.ClearSearchCommand);
                    var toolbar = Assert.IsType<System.Windows.Controls.WrapPanel>(clearSearch.Parent);
                    var clearIndex = toolbar.Children.IndexOf(clearSearch);
                    Assert.Same(vm.ClearLogsCommand, Assert.IsType<System.Windows.Controls.Button>(toolbar.Children[clearIndex + 1]).Command);
                    Assert.Same(vm.ExportLogsCommand, Assert.IsType<System.Windows.Controls.Button>(toolbar.Children[clearIndex + 2]).Command);
                    Assert.Equal(configuredInputs.Count, lists[0].Items.Count);
                    Assert.Equal(configuredOutputs.Count, lists[1].Items.Count);
                    Assert.True(lists[0].IsReadOnly);
                    Assert.True(lists[1].IsReadOnly);
                    Assert.Equal(8, lists[0].Columns.Count);
                    Assert.Equal(9, lists[1].Columns.Count);
                    Assert.NotEmpty(VisualChildren(lists[0]).OfType<System.Windows.Shapes.Ellipse>());
                    lists[0].SelectedIndex = 0;
                    lists[0].UpdateLayout();
                    var selectedCell = VisualChildren(lists[0]).OfType<System.Windows.Controls.DataGridCell>().First(cell => cell.IsSelected);
                    var background = Assert.IsType<System.Windows.Media.SolidColorBrush>(selectedCell.Background);
                    Assert.True(background.Color.R < 128 && background.Color.G < 128 && background.Color.B < 128);
                    Assert.DoesNotContain(VisualChildren(lists[0]).OfType<System.Windows.Controls.Button>(), button => button.Command == vm.ToggleOutputCommand);
                    Assert.DoesNotContain(VisualChildren(view).OfType<System.Windows.Controls.Button>(), button =>
                        button.Command == vm.SetOutputOnCommand || button.Command == vm.SetOutputOffCommand);
                    var toggle = VisualChildren(lists[1]).OfType<System.Windows.Controls.Button>().First(button => button.Command == vm.ToggleOutputCommand);
                    Assert.Equal(System.Windows.Visibility.Visible, toggle.Visibility);
                    Assert.Same(vm.ToggleOutputCommand, toggle.Command);
                    Assert.Same(toggle.DataContext, toggle.CommandParameter);
                    Assert.False(toggle.IsEnabled);
                    lists[0].ScrollIntoView(vm.Inputs[0], lists[0].Columns.Single(column => column.SortMemberPath == "Configuration.Tube"));
                    lists[0].Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    lists[0].UpdateLayout();
                    var text = VisualChildren(lists[0]).OfType<System.Windows.Controls.TextBlock>().Select(block => block.Text).ToArray();
                    Assert.Contains("1-DI0", text);
                    lists[0].ScrollIntoView(vm.Inputs[0], lists[0].Columns.Single(column => column.SortMemberPath == "Configuration.Description"));
                    lists[0].Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    lists[0].UpdateLayout();
                    Assert.Contains(VisualChildren(lists[0]).OfType<System.Windows.Controls.TextBlock>(), block => block.Text == "START按钮");
                    lists[1].ScrollIntoView(vm.Outputs.Last(), lists[1].Columns[0]);
                    lists[1].Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    lists[1].UpdateLayout();
                    Assert.Contains(VisualChildren(lists[1]).OfType<System.Windows.Controls.TextBlock>(), block => block.Text == configuredOutputs[^1].Id);
                    Assert.False(vm.SetOutputOnCommand.CanExecute(null));
                }
                catch (Exception exception) { error = exception; }
                finally { window.Close(); }
            };
            window.ShowDialog();
            session.DetachNotifications();
            // 本用例只显示未连接页面，没有启动驱动操作；释放仍按会话异步流程验证。
            var shutdown = session.ShutdownAsync();
            Assert.True(shutdown.IsCompletedSuccessfully);
            if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        });
    }

    private static IEnumerable<System.Windows.DependencyObject> VisualChildren(System.Windows.DependencyObject parent)
    {
        yield return parent;
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
            foreach (var child in VisualChildren(System.Windows.Media.VisualTreeHelper.GetChild(parent, index))) yield return child;
    }

    [Fact]
    public async Task MissingConfiguration_DoesNotCreateFilesOrFallBackToControllerPoints()
    {
        using var config = new IoControlConfigFixture();
        File.Delete(config.Service.InputConfigPath);
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new IoControlViewModel(session, config.Service);
            Assert.Empty(vm.Inputs);
            Assert.Empty(vm.Outputs);
            Assert.NotEmpty(vm.ConfigurationMessage);
            Assert.False(File.Exists(config.Service.InputConfigPath));
        }
        finally { await session.ShutdownAsync(); }
    }
}

internal sealed class IoControlConfigFixture : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "io-control-" + Guid.NewGuid().ToString("N"));
    public IoConfigService Service { get; }
    public IoControlConfigFixture()
    {
        Service = new IoConfigService(_directory);
        Service.SaveInputs(Enumerable.Range(0, 8).Select(i => new IoPointConfiguration { Id = $"DI{i}", Name = $"Input{i}" }).ToList());
        Service.SaveOutputs(Enumerable.Range(0, 8).Select(i => new IoPointConfiguration { Id = $"DO{i}", Name = $"Output{i}" }).ToList());
    }
    public void Dispose() => Directory.Delete(_directory, true);
}
