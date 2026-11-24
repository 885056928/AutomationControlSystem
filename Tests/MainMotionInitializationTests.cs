using Main.ViewModels;
using Motion.Models;
using Motion.Services;
using RunTimeData.Services;

namespace Tests;

public sealed class MainMotionInitializationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Main_InitializesOnlyWhenRequestedOnceAndShowsActualConnectionResult(bool rejected)
    {
        var controller = new ConfiguredMotionControllerTests.RecordingController("SelectedCard") { RejectConnect = rejected };
        using var vm = new MainViewModel("operator", new FakeUserService(), null, null, null,
            new MotionControlManager(controller, new RuntimeDataStore()));
        try
        {
            Assert.Equal(0, controller.Connects);
            Assert.All(vm.Modules.Values, module => Assert.False(module.IsRunning));
            var task = vm.InitializeMotionAsync();
            Assert.True(task.IsCompletedSuccessfully);
            Assert.Same(task, vm.InitializeMotionAsync());
            Assert.Equal(1, controller.Connects);
            Assert.Equal(!rejected, vm.IsStartupReady);
            if (rejected) Assert.Contains("connect rejected", vm.MotionStartupMessage);
            else { Assert.Contains("SelectedCard", vm.MotionStartupMessage); Assert.True(vm.AxisControl.Session.IsStateConfirmed); }
            var main = vm.Modules[ModuleNames.MainModule];
            Assert.Equal(!rejected, main.IsRunning);
            if (!rejected)
            {
                Assert.Same(vm.AxisControl.Session.Manager, main.Devices.Motion);
                Assert.All(vm.Modules.Values, module => Assert.Same(main.Devices, module.Devices));
                Assert.Equal("SelectedCard", Assert.Single(main.Devices.Axes).AxisId);
                Assert.Equal("QSelectedCard", Assert.Single(main.Devices.IoPoints).PointId);
            }
            Assert.Equal(7, main.Modules.Count);
            Assert.All(main.Modules, pair =>
            {
                Assert.Same(vm.Modules[pair.Key], pair.Value);
                Assert.Equal(!rejected, pair.Value.IsRunning);
            });
            Assert.Equal(0, controller.Commands);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
        Assert.Equal(1, controller.Disposals);
        Assert.All(vm.Modules.Values, module => Assert.False(module.IsRunning));
    }
}
