using BasicConfig.Models;
using BasicConfig.Services;
using Common.Services;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Tool.ViewModels;

namespace Tests;

public sealed class SolenoidValveConfigEditorTests
{
    [Fact]
    public async Task ValveDropdown_UsesDarkPopupAndKeepsPointTextEditable()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var view = new Tool.Views.SolenoidValveConfigView();
            view.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative)
            });
            view.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("/Tool;component/Resources/ToolTheme.xaml", UriKind.Relative)
            });
            view.Measure(new Size(960, 600));
            view.Arrange(new Rect(0, 0, 960, 600));

            var boxes = LogicalChildren(view).OfType<ComboBox>().ToArray();
            Assert.Equal(4, boxes.Length);
            foreach (var box in boxes)
            {
                box.ApplyTemplate();
                Assert.Same(view.FindResource("IndustrialComboBoxStyle"), box.Style);
                var popup = Assert.IsType<Popup>(box.Template.FindName("PART_Popup", box));
                var surface = Assert.IsType<Border>(popup.Child);
                Assert.Equal(BrushColor(view.FindResource("SurfaceBrush")), BrushColor(surface.Background));
                Assert.Equal(BrushColor(view.FindResource("TextPrimaryBrush")), BrushColor(box.Foreground));

                if (!box.IsEditable) continue;
                var editor = Assert.IsType<TextBox>(box.Template.FindName("PART_EditableTextBox", box));
                Assert.Equal(Visibility.Visible, editor.Visibility);
                box.Text = "Q0000.14";
                Assert.Equal(box.Text, editor.Text);
                Assert.Equal(BrushColor(box.Foreground), BrushColor(editor.Foreground));
                editor.Text = "Q0000.15";
                Assert.Equal(editor.Text, box.Text);
            }

            var editable = boxes.First(box => box.IsEditable);
            var item = new HighlightedComboBoxItem { Style = editable.ItemContainerStyle, Content = "Q0000.14" };
            editable.ItemsSource = null;
            editable.Items.Add(item);
            item.ApplyTemplate();
            var itemBorder = Assert.IsType<Border>(item.Template.FindName("ItemBorder", item));
            item.Highlight();
            Assert.Equal(BrushColor(view.FindResource("BorderBrush")), BrushColor(itemBorder.Background));
            item.IsSelected = true;
            Assert.Equal(BrushColor(view.FindResource("AccentBrush")), BrushColor(itemBorder.BorderBrush));
        });
    }

    private static Color BrushColor(object brush) => Assert.IsType<SolidColorBrush>(brush).Color;

    private sealed class HighlightedComboBoxItem : ComboBoxItem
    {
        public void Highlight() => IsHighlighted = true;
    }

    private static IEnumerable<DependencyObject> LogicalChildren(DependencyObject parent)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in LogicalChildren(child)) yield return descendant;
        }
    }

    [Fact]
    public async Task Editor_SavesMainFormatAndKeepsDraftOnValidationOrFileConflict()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"valve-editor-{Guid.NewGuid():N}");
        try
        {
            var io = new IoConfigService(directory);
            io.SaveInputs([Io("I0"), Io("I1")]);
            io.SaveOutputs([Io("Q0")]);
            await StaTestRunner.RunAsync(() =>
            {
                var vm = new SolenoidValveConfigViewModel(directory);
                var service = new SolenoidValveConfigService(directory);
                vm.LoadExisting();
                Assert.False(File.Exists(service.ConfigPath));
                vm.LoadCommand.Execute(null);
                vm.AddCommand.Execute(null);
                var draft = Assert.IsType<SolenoidValveDraft>(vm.Draft);
                var view = new Tool.Views.SolenoidValveConfigView { DataContext = vm };
                view.Measure(new System.Windows.Size(960, 600));
                view.Arrange(new System.Windows.Rect(0, 0, 960, 600));
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Assert.Same(vm.Valves, Assert.IsType<DataGrid>(view.FindName("ValveGrid")).ItemsSource);
                var polarity = Assert.IsType<ComboBox>(view.FindName("ExtendOnEditor"));
                Assert.Equal(0, polarity.SelectedIndex);
                polarity.SelectedIndex = 1;
                Assert.True(draft.ExtendOn);
                draft.Id = "V1";
                draft.Name = "测试阀";
                draft.OutputId = "Q0";
                draft.ExtendedInputId = "I0";
                draft.RetractedInputId = "I0";
                draft.IsEnabled = true;
                vm.SaveCommand.Execute(null);
                Assert.Empty(service.Load());
                Assert.Same(draft, vm.Draft);

                draft.RetractedInputId = "I1";
                vm.SaveCommand.Execute(null);
                Assert.Null(vm.Draft);
                Assert.Equal("I1", Assert.Single(service.Load()).RetractedInputId);
                Assert.True(vm.SelectedValve!.IsEnabled);

                vm.EditCommand.Execute(null);
                vm.Draft!.Name = "改动";
                var external = File.ReadAllText(service.ConfigPath) + Environment.NewLine;
                File.WriteAllText(service.ConfigPath, external);
                vm.SaveCommand.Execute(null);
                Assert.NotNull(vm.Draft);
                Assert.Equal(external, File.ReadAllText(service.ConfigPath));
                vm.CancelCommand.Execute(null);
                vm.LoadCommand.Execute(null);
                vm.DeleteCommand.Execute(null);
                Assert.Single(service.Load());
                vm.ConfirmDeleteCommand.Execute(null);
                Assert.Empty(service.Load());

                File.WriteAllText(service.ConfigPath, """[{"ID":"V2","Name":"待接线"}]""");
                vm.LoadCommand.Execute(null);
                Assert.False(Assert.Single(vm.Valves).IsEnabled);
                vm.EditCommand.Execute(null);
                Assert.Equal("V2", vm.Draft!.Id);
            });
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Tool_UsesConfiguredPageNameAndRejectsInputFileAsValveConfig()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"valve-menu-{Guid.NewGuid():N}");
        try
        {
            var io = new IoConfigService(directory);
            io.SaveInputs([Io("I0")]);
            var original = File.ReadAllText(io.InputConfigPath);
            var menus = new AppMenuConfigService(Path.Combine(directory, "AppMenuConfig.json"));
            File.WriteAllText(menus.ConfigPath, """
                {"menus":[{"title":"自定义数据库","name":"Database"},{"title":"现场阀配置","name":"SolenoidValveConfig"}]}
                """);
            await StaTestRunner.RunAsync(() =>
            {
                using var tool = new ToolMainViewModel(menus);
                Assert.Equal("自定义数据库", tool.MenuItems[0].Title);
                tool.SelectedMenu = Assert.Single(tool.MenuItems, item => item.Name == "SolenoidValveConfig");
                Assert.Equal("现场阀配置", tool.SelectedMenu.Title);
                var vm = tool.SolenoidValveConfig;
                vm.ConfigFilePath = io.InputConfigPath;
                vm.LoadCommand.Execute(null);
                Assert.False(vm.AddCommand.CanExecute(null));
                Assert.Equal(vm.StatusMessage, tool.StatusMessage);
                Assert.Equal(original, File.ReadAllText(io.InputConfigPath));
            });
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static IoPointConfiguration Io(string id) => new() { Id = id, ControllerId = "Simulation" };
}
