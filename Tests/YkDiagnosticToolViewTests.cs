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
                    if (pending)
                    {
                        await vm.ConnectLocalCommand.ExecuteAsync(null);
                        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.PowerOn");
                        await vm.ExecuteCommand.ExecuteAsync(null);
                        Assert.True(vm.IsConfirmationPending); Assert.Equal(0, session.Executions);
                    }
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    window.UpdateLayout();
                    if (pending) Assert.True(((Button)window.FindName("CancelExecutionButton")).IsKeyboardFocused);
                    var editor = (TextBox)window.FindName("ParameterEditor");
                    var result = (TextBox)window.FindName("ResultViewer");
                    Assert.True(editor.ActualWidth > 200); Assert.True(editor.ActualHeight > 50);
                    Assert.True(result.ActualWidth > 200); Assert.True(result.IsReadOnly);
                    var selector = (ComboBox)window.FindName("GroupSelector");
                    if (!pending)
                    {
                        selector.IsDropDownOpen = true;
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.True(((Popup)selector.Template.FindName("PART_Popup", selector)).IsOpen);
                        selector.IsDropDownOpen = false;
                    }
                    var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(window);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file = File.Create(Path.Combine(Path.GetTempPath(), $"yk-tool-preview-{width}.png")); encoder.Save(file);
                }
                catch (Exception error) { failure = error; }
                finally { window.Close(); }
            };
            window.ShowDialog();
            Assert.Equal(1, session.Disposals);
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }
}
