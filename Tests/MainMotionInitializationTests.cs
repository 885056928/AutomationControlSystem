using Main.ViewModels;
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
        await StaTestRunner.RunAsync(() =>
        {
            var controller = new ConfiguredMotionControllerTests.RecordingController("SelectedCard") { RejectConnect = rejected };
            using var vm = new MainViewModel("operator", new FakeUserService(), null, null, null,
                new MotionControlManager(controller, new RuntimeDataStore()));
            Assert.Equal(0, controller.Connects);
            var task = vm.InitializeMotionAsync();
            Assert.True(task.IsCompletedSuccessfully);
            Assert.Same(task, vm.InitializeMotionAsync());
            Assert.Equal(1, controller.Connects);
            if (rejected) Assert.Contains("connect rejected", vm.MotionStartupMessage);
            else { Assert.Contains("SelectedCard", vm.MotionStartupMessage); Assert.True(vm.AxisControl.Session.IsStateConfirmed); }
            Assert.True(vm.ShutdownMotionAsync().IsCompletedSuccessfully);
            Assert.Equal(1, controller.Disposals);
        });
    }
}
