using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YK_Ethercat.Tool.ViewModels;
using YK_Ethercat.Tool.Views;

namespace Tests;

public sealed class YkDiagnosticToolViewTests
{
    [Theory]
    [InlineData(1280, 820, false)]
    [InlineData(980, 720, true)]
    public async Task Window_LayoutsAndConfirmsWithoutNativeConnection(int width, int height, bool pending)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkDiagnosticToolTests.FakeSession();
            var vm = new DiagnosticViewModel(session);
            var window = new DiagnosticWindow(vm) { Width = width, Height = height };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    Assert.False(vm.IsConnected);
                    var menu = Assert.IsType<ListBox>(window.FindName("NavigationMenu"));
                    Assert.Equal(6, menu.Items.Count);
                    var container = Assert.IsType<ContentControl>(window.FindName("PageContainer"));
                    Assert.Single(VisualChildren(container).OfType<DiagnosticConnectionView>());
                    Capture(window, $"yk-tool-connection-{width}.png");
                    foreach (var group in vm.Groups)
                    {
                        menu.SelectedItem = vm.Menus.Single(item => item.Id == group.Id);
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        var commandPage = Assert.Single(VisualChildren(container).OfType<DiagnosticCommandView>());
                        Assert.Same(vm, commandPage.DataContext);
                        Assert.All(vm.VisibleCommands, command => Assert.Equal(group.Id, command.Group));
                    }
                    Assert.False(vm.IsConnected); Assert.Equal(0, session.Executions);
                    menu.SelectedItem = vm.Menus.Single(item => item.Id == "Axis");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var page = Assert.Single(VisualChildren(container).OfType<DiagnosticCommandView>());
                    if (!pending)
                    {
                        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.ReadAxisActualPosition");
                        vm.ParameterJson = "{\"axisIndex\":7}";
                        vm.SearchText = "ReadAxisActual";
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Equal("{\"axisIndex\":7}", vm.ParameterJson);
                        menu.SelectedItem = vm.Menus[0];
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Single(VisualChildren(container).OfType<DiagnosticConnectionView>());
                        menu.SelectedItem = vm.Menus.Single(item => item.Id == "Axis");
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        page = Assert.Single(VisualChildren(container).OfType<DiagnosticCommandView>());
                        Assert.Equal("{\"axisIndex\":7}", vm.ParameterJson);
                        vm.SearchText = "NoSuchDiagnosticCommand";
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Empty(vm.VisibleCommands); Assert.Null(vm.SelectedCommand);
                        Assert.Contains(VisualChildren(page).OfType<TextBlock>(), text => text.IsVisible && text.Text.Contains("没有匹配的指令"));
                        vm.ClearSearchCommand.Execute(null);
                    }
                    if (pending)
                    {
                        await vm.ConnectLocalCommand.ExecuteAsync(null);
                        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.PowerOn");
                        await vm.ExecuteCommand.ExecuteAsync(null);
                        Assert.True(vm.IsConfirmationPending); Assert.Equal(0, session.Executions);
                    }
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    window.UpdateLayout();
                    if (pending) Assert.True(((Button)page.FindName("CancelExecutionButton")).IsKeyboardFocused);
                    var editor = (TextBox)page.FindName("ParameterEditor");
                    var result = (TextBox)page.FindName("ResultViewer");
                    Assert.True(editor.ActualWidth > 200); Assert.True(editor.ActualHeight > 50);
                    Assert.True(result.ActualWidth > 200); Assert.True(result.IsReadOnly);
                    var selector = (ComboBox)page.FindName("CommandSelector");
                    Assert.Same(vm.SelectedCommand, selector.SelectedItem);
                    if (!pending)
                    {
                        selector.IsDropDownOpen = true;
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.True(((Popup)selector.Template.FindName("PART_Popup", selector)).IsOpen);
                        selector.IsDropDownOpen = false;
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        window.UpdateLayout();
                        Assert.Contains(VisualChildren(selector).OfType<TextBlock>(), text => text.Text == vm.SelectedCommand!.Key);
                    }
                    Capture(window, $"yk-tool-preview-{width}.png");
                }
                catch (Exception error) { failure = error; }
                finally { window.Close(); }
            };
            window.ShowDialog();
            Assert.Equal(1, session.Disposals);
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }
    private static void Capture(Window window, string name)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(Path.GetTempPath(), name)); encoder.Save(file);
    }
    private static IEnumerable<DependencyObject> VisualChildren(DependencyObject parent)
    {
        yield return parent;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            foreach (var child in VisualChildren(VisualTreeHelper.GetChild(parent, index))) yield return child;
    }
}
