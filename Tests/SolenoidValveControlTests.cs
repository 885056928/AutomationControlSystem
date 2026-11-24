using Motion.Services;
using RunTimeData.Models;
using RunTimeData.Services;
using BasicConfig.Services;
using Pages.ViewModels;
using Pages.Views;
using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Tests;

public sealed class SolenoidValveControlTests
{
    [Fact]
    public async Task Extend_UsesLogicalPolarityAndRequiresExclusivePositionFeedback()
    {
        await using var manager = CreateManager(extended: false, retracted: false);
        await manager.ConnectAsync();
        var valve = CreateValve(outputReverse: true);

        var result = await valve.SetPositionAsync(manager, extend: true, CancellationToken.None);

        Assert.True(result.Success);
        var state = valve.ReadState(manager.RuntimeDataStore.Current);
        Assert.True(state.Extended);
        Assert.False(state.Retracted);
        Assert.True(state.Output);
        Assert.False(manager.RuntimeDataStore.Current.DigitalIo.Points.Single(point => point.PointId == "DO").Value);
    }

    [Theory]
    [InlineData(false, true, "Controller")]
    [InlineData(false, false, "OtherController")]
    public async Task ConflictingFeedbackOrMismatchedBinding_BlocksOutputWrite(bool extended, bool retracted, string controllerId)
    {
        await using var manager = CreateManager(extended, retracted, output: false);
        await manager.ConnectAsync();

        var result = await CreateValve(controllerId: controllerId).SetPositionAsync(manager, extend: true, CancellationToken.None);

        Assert.False(result.Success);
        Assert.False(manager.RuntimeDataStore.Current.DigitalIo.Points.Single(point => point.PointId == "DO").Value);
    }

    [Fact]
    public async Task MissingTargetFeedback_TimesOutWithoutReversingTheOutput()
    {
        await using var manager = CreateManager(extended: true, retracted: true);
        await manager.ConnectAsync();

        var result = await CreateValve(timeoutMs: 20).SetPositionAsync(manager, extend: true, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("超时", result.Message);
        Assert.True(manager.RuntimeDataStore.Current.DigitalIo.Points.Single(point => point.PointId == "DO").Value);
    }

    [Fact]
    public async Task Page_BindsValveConfigurationAndBlocksUnsafeOrStaleActions()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"valve-config-{Guid.NewGuid():N}");
        try
        {
            var config = new SolenoidValveConfigService(directory);
            config.EnsureCreated();
            Assert.Empty(config.Load());
            var io = new IoConfigService(directory);
            io.SaveOutputs([new() { Id = "DO", ControllerId = "Controller" }]);
            io.SaveInputs([
                new() { Id = "DI_Extend", ControllerId = "Controller", Reverse = true },
                new() { Id = "DI_Retract", ControllerId = "Controller" }
            ]);
            File.WriteAllText(config.ConfigPath, """
                [{"ID":"V1","Name":"Test Valve","OutputId":"DO","ExtendedInputId":"DI_Extend",
                  "RetractedInputId":"DI_Retract","ExtendOn":true,"IsEnable":true}]
                """);
            config.EnsureCreated();

            await StaTestRunner.RunAsync(() =>
            {
                var manager = CreateManager(extended: true, retracted: true);
                var users = new FakeUserService();
                Assert.True(users.Authenticate("engineer", "123456"));
                var session = new MotionControlSessionViewModel(manager, users, null);
                try
                {
                    var machineIdle = false;
                    using var vm = new SolenoidValveViewModel(session, () => machineIdle, config, io);
                    vm.ReloadConfiguration();
                    var view = new SolenoidValveView { DataContext = vm };
                    view.Measure(new System.Windows.Size(720, 480));
                    view.Arrange(new System.Windows.Rect(0, 0, 720, 480));
                    // 脱离窗口的测试页也需要处理 WPF 排队的继承 DataContext 绑定。
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    Assert.Same(vm.ExtendCommand, Assert.IsType<Button>(view.FindName("ExtendButton")).Command);
                    Assert.Same(vm.RetractCommand, Assert.IsType<Button>(view.FindName("RetractButton")).Command);
                    Assert.Same(vm.DetectCommand, Assert.IsType<Button>(view.FindName("DetectButton")).Command);
                    Assert.Single(vm.Valves);
                    Assert.NotNull(vm.SelectedValve?.Control);
                    Assert.Null(vm.Retracted);

                    Assert.True(manager.ConnectAsync().IsCompletedSuccessfully);
                    Assert.True(vm.DetectCommand.CanExecute(null));
                    Assert.False(vm.RetractCommand.CanExecute(null));
                    Assert.True(vm.DetectCommand.ExecuteAsync(null).IsCompletedSuccessfully);
                    Assert.True(vm.Retracted);
                    Assert.False(vm.Extended);
                    Assert.True(manager.RuntimeDataStore.Current.DigitalIo.Points.Single(point => point.PointId == "DO").Value);

                    machineIdle = true;
                    Assert.True(vm.RetractCommand.CanExecute(null));
                    Assert.True(vm.RetractCommand.ExecuteAsync(null).IsCompletedSuccessfully);
                    Assert.False(manager.RuntimeDataStore.Current.DigitalIo.Points.Single(point => point.PointId == "DO").Value);

                    File.WriteAllText(config.ConfigPath, "invalid");
                    vm.ReloadConfiguration();
                    Assert.Empty(vm.Valves);
                    Assert.False(vm.ExtendCommand.CanExecute(null));
                    Assert.Contains(config.ConfigPath, vm.ConfigurationMessage);
                    Assert.Equal("invalid", File.ReadAllText(config.ConfigPath));
                }
                finally
                {
                    Assert.True(session.ShutdownAsync().IsCompletedSuccessfully);
                }
            });
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static SolenoidValveControl CreateValve(bool outputReverse = false, string controllerId = "Controller", int timeoutMs = 1000)
    {
        // 伸出传感器为低电平有效，缩回传感器为高电平有效。
        return new SolenoidValveControl(new("DO", controllerId, outputReverse), new("DI_Extend", "Controller", true),
            new("DI_Retract", "Controller", false), extendOn: true, TimeSpan.FromMilliseconds(timeoutMs));
    }

    private static MotionControlManager CreateManager(bool extended, bool retracted, bool output = true)
    {
        return new MotionControlManager(new SimulationMotionController(io:
        [
            new() { PointId = "DO", ControllerId = "Controller", Direction = DigitalIoDirection.Output, Value = output },
            new() { PointId = "DI_Extend", ControllerId = "Controller", Direction = DigitalIoDirection.Input, Value = extended },
            new() { PointId = "DI_Retract", ControllerId = "Controller", Direction = DigitalIoDirection.Input, Value = retracted }
        ]), new RuntimeDataStore());
    }
}
