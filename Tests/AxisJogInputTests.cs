using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Motion.Services;
using Pages.ViewModels;
using Pages.Views;
using RunTimeData.Services;

namespace Tests;

public sealed class AxisJogInputTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HoldKey_RemainsEnabledDuringJog_AndReleaseOrFocusLossStops(bool loseFocus)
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
                await vm.ConnectCommand.ExecuteAsync(null);
                vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
                await vm.EnableCommand.ExecuteAsync(null);
                window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative) });
                window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative) });
                var view = new AxisControlView { DataContext = vm };
                window.Content = view;
                window.Width = 1120;
                window.Height = 800;
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                var tabs = (TabControl)view.FindName("AxisMotionTabs");
                tabs.SelectedIndex = 3;
                window.UpdateLayout();
                var button = (Button)view.FindName("JogPositiveButton");
                button.Focus();
                var source = PresentationSource.FromVisual(button)!;
                button.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                await ModuleTestingTests.Until(() => vm.SelectedConfiguredAxis!.IsMoving == true);
                Assert.True(vm.IsManualRunActive);
                Assert.True(button.IsEnabled);
                Assert.False(((ListBox)view.FindName("AxisCards")).IsEnabled);
                if (loseFocus) ((Button)view.FindName("AxisStopButton")).Focus();
                else button.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Space) { RoutedEvent = Keyboard.PreviewKeyUpEvent });
                await vm.ManualMotionTask.WaitAsync(TimeSpan.FromSeconds(3));
                Assert.False(vm.SelectedConfiguredAxis!.IsMoving);
                Assert.True(vm.SelectedAxis!.IsMotionDone);
                Assert.False(vm.IsManualRunActive);
                Assert.True(vm.CanSelectAxis);
                Assert.Equal(7, vm.JogMotion.Parameters.Count);
            }
            finally
            {
                await session.ShutdownAsync();
            }
        });
    }
}
