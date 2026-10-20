using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Tool.ViewModels;
using Tool.Views;
using WpfControlLibrary.Controls;

namespace Tests;

public sealed class MessageDialogIntegrationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfigDelete_SharedDialogCancelsWithoutSavingAndConfirmsOriginalCommand(bool axis)
    {
        var directory = Path.Combine(Path.GetTempPath(), "message-dialog-config-" + Guid.NewGuid().ToString("N"));
        try
        {
            await StaTestRunner.RunAsync(() =>
            {
                UserControl view;
                Action request;
                Func<bool> pending;
                Func<string> readFile;
                if (axis)
                {
                    var vm = new AxisConfigViewModel(directory);
                    vm.LoadCommand.Execute(null);
                    view = new AxisConfigView { DataContext = vm };
                    request = () => vm.DeleteCommand.Execute(null);
                    pending = () => vm.IsDeletePending;
                    readFile = () => File.ReadAllText(vm.LoadedPath);
                }
                else
                {
                    var vm = new IoConfigViewModel(directory);
                    vm.LoadCommand.Execute(null);
                    view = new IoConfigView { DataContext = vm };
                    request = () => vm.DeleteCommand.Execute(null);
                    pending = () => vm.IsDeletePending;
                    readFile = () => File.ReadAllText(vm.LoadedPath);
                }
                var window = new Window { Width = 1000, Height = 720, Content = view };
                window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Tool;component/Resources/ToolTheme.xaml", UriKind.Relative) });
                Exception? failure = null;
                window.ContentRendered += async (_, _) =>
                {
                    try
                    {
                        var dialog = Assert.IsType<MessageDialog>(view.FindName("DeleteDialog"));
                        var before = readFile();
                        request();
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.True(dialog.IsOpen);
                        Assert.Equal(before, readFile());
                        ((Button)dialog.FindName("CancelButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert.False(pending());
                        Assert.Equal(before, readFile());
                        request();
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        ((Button)dialog.FindName("ConfirmButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert.False(pending());
                        Assert.NotEqual(before, readFile());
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
                if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            });
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
