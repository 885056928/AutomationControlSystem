using Main.ViewModels;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;
using Pages.ViewModels;
using RunTimeData.Models;
using RunTimeData.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Tests;

public sealed class ProductInfoTests
{
    [Fact]
    public void Statistics_SeparateStateDurationsAndUseOnlyConfirmedUnitsForUph()
    {
        var clock = new ManualClock();
        var stats = new ProductInfoViewModel(clock);
        clock.Advance(TimeSpan.FromHours(1));
        stats.Update(EquipmentActivity.Standby, null);
        Assert.Equal(TimeSpan.Zero, stats.Runtime);
        Assert.Null(stats.UnitsPerHour);

        clock.Advance(TimeSpan.FromHours(25));
        stats.Update(EquipmentActivity.Production, null);
        Assert.Equal("25:00:00", stats.StandbyText);
        clock.Advance(TimeSpan.FromMinutes(15));
        stats.Update(EquipmentActivity.Alarm, 60);
        clock.Advance(TimeSpan.FromMinutes(3));
        stats.Update(EquipmentActivity.Unconfirmed, 60);
        clock.Advance(TimeSpan.FromMinutes(2));
        stats.Update(EquipmentActivity.Setup, 60);
        clock.Advance(TimeSpan.FromMinutes(1));
        stats.Update(EquipmentActivity.NotReady, 60);

        Assert.Equal(TimeSpan.FromHours(25) + TimeSpan.FromMinutes(21), stats.Runtime);
        Assert.Equal(TimeSpan.FromMinutes(15), stats.Production);
        Assert.Equal(TimeSpan.FromMinutes(3), stats.Alarm);
        Assert.Equal(TimeSpan.FromMinutes(2), stats.Unconfirmed);
        Assert.Equal(TimeSpan.FromMinutes(1), stats.Setup);
        Assert.Equal(240d, stats.UnitsPerHour);
        clock.Advance(TimeSpan.FromHours(10));
        stats.Update(EquipmentActivity.NotReady, 60);
        Assert.Equal(TimeSpan.FromHours(25) + TimeSpan.FromMinutes(21), stats.Runtime);
    }

    [Fact]
    public async Task Main_PublishesConfirmedAxisAlarmAndProductionCountToProductInfo()
    {
        await ModuleTestViewTests.InWindow(async _ =>
        {
            var store = new RuntimeDataStore();
            var controller = new ConfiguredMotionControllerTests.RecordingController("Offline");
            using var vm = new MainViewModel("operator", new FakeUserService(), null, null, null,
                new MotionControlManager(controller, store));
            try
            {
                Assert.Equal(EquipmentActivity.NotReady, vm.ProductInfo.Activity);
                await vm.InitializeMotionAsync();
                Assert.Equal(EquipmentActivity.Standby, vm.ProductInfo.Activity);
                var main = Assert.IsType<MainModule>(vm.Modules[ModuleNames.MainModule]);
                Assert.Null(vm.ProductInfo.ProducedUnits);
                main.ReportProducedUnits(60);
                store.Publish(store.Current with { Axes = [new AxisRuntimeState { AxisId = "X", DriveAlarmActive = true }] });
                Assert.Equal(EquipmentActivity.Alarm, vm.ProductInfo.Activity);
                Assert.Equal(60, vm.ProductInfo.ProducedUnits);
                Assert.Null(vm.ProductInfo.UnitsPerHour);
                store.Publish(store.Current with { Axes = [] });
                Assert.Equal(EquipmentActivity.Standby, vm.ProductInfo.Activity);
                Assert.Equal(0, controller.Commands);
            }
            finally
            {
                await vm.ShutdownMotionAsync();
            }
        });
    }

    [Theory]
    [InlineData("IndustrialTheme.xaml", 900)]
    [InlineData("IndustrialLightTheme.xaml", 460)]
    public async Task ProductPage_DisplaysDurationsAndConfirmedUph(string theme, int width)
    {
        await ModuleTestViewTests.InWindow(async window =>
        {
            var clock = new ManualClock();
            var stats = new ProductInfoViewModel(clock);
            stats.Update(EquipmentActivity.Production, null);
            clock.Advance(TimeSpan.FromMinutes(30));
            stats.Update(EquipmentActivity.Alarm, 96);
            window.Width = width;
            window.Height = 520;
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("/WpfControlLibrary;component/Themes/" + theme, UriKind.Relative)
            });
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative)
            });
            var page = new Pages.Views.ProductInfoView { DataContext = stats };
            window.Content = page;
            await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            window.UpdateLayout();
            var labels = Descendants(page).OfType<TextBlock>().ToArray();
            Assert.Contains(labels, label => label.Text == "生产时间");
            Assert.Contains(labels, label => label.Text == "报警时间");
            Assert.Contains(labels, label => label.Text == "UPH（件/小时）");
            Assert.Contains(labels, label => label.Text == "00:30:00");
            Assert.Contains(labels, label => label.Text == stats.ProducedUnitsText);
            var rate = Assert.Single(labels, label => label.Text == stats.UnitsPerHourText);
            Assert.True(rate.ActualWidth > 0);
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public void Advance(TimeSpan interval) => _ticks += interval.Ticks;
    }
}
