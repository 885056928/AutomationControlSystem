using System.IO;
using BasicConfig.Services;
using Main.Startup;
using Motion.Abstractions;
using Motion.Services;

namespace Tests;

public sealed class MotionStartupConfigurationTests
{
    [Fact]
    public async Task BuiltInControllers_AreSelectedFromConfigurationWithoutConnectingDuringConstruction()
    {
        using var files = new AxisControlConfigFixture();
        files.Service.Save([new() { AxisNo = 7, AxisName = "A", ControllerId = "YK_Ethercat", Type = "Test" }]);
        var io = new IoConfigService(files.Directory);
        io.SaveInputs([new() { Id = "I0001.00", Name = "Input", ControllerId = "YK_Ethercat" }]);
        io.SaveOutputs([new() { Id = "Q0000.31", Name = "Output", ControllerId = "YK_Ethercat" }]);
        var startup = new MotionStartupConfiguration(files.Service, io);
        var registration = Assert.Single(startup.CreateDefaultRegistrations());
        Assert.IsType<YkEthercatMotionController>(registration.Controller);
        Assert.Equal(RunTimeData.Models.MotionConnectionState.Disconnected, registration.Controller.ConnectionState);
        await registration.Controller.DisposeAsync(); // 未连接对象释放不加载原生库。
        files.Service.Save([new() { AxisNo = 7, AxisName = "A", ControllerId = "Simulation", Type = "Test" }]);
        io.SaveInputs([]); io.SaveOutputs([]);
        registration = Assert.Single(startup.CreateDefaultRegistrations());
        var simulated = Assert.IsType<SimulationMotionController>(registration.Controller);
        await simulated.ConnectAsync();
        Assert.Equal("A", Assert.Single((await simulated.ReadSnapshotAsync()).Axes).AxisId);
        await simulated.DisposeAsync();
    }

    [Fact]
    public async Task Configuration_GroupsAxesAndEnabledIoAndCreatesEachRequiredControllerOnce()
    {
        using var files = new AxisControlConfigFixture();
        files.Service.Save([new() { AxisNo = 7, AxisName = "A", ControllerId = "YK_Ethercat", Type = "Test" }]);
        var io = new IoConfigService(files.Directory);
        io.SaveInputs([new() { Id = "I0", Name = "Input", ControllerId = "YK_Ethercat" }]);
        io.SaveOutputs([new() { Id = "Q0", Name = "Output", ControllerId = "yk_ethercat" }, new() { Id = "Unused", Name = "Disabled", ControllerId = "UnusedCard", IsEnabled = false }]);
        var startup = new MotionStartupConfiguration(files.Service, io);
        var group = Assert.Single(startup.Load());
        Assert.Equal("YK_Ethercat", group.ControllerId); Assert.Single(group.Axes); Assert.Single(group.Inputs); Assert.Single(group.Outputs);
        var creates = 0;
        var registrations = startup.CreateRegistrations(new Dictionary<string, Func<ControllerConfiguration, IMotionController>>
        {
            ["YK_Ethercat"] = config => { creates++; return new ConfiguredMotionControllerTests.RecordingController(config.Axes[0].AxisName); }
        });
        Assert.Equal(1, creates); var registration = Assert.Single(registrations);
        Assert.Equal(new[] { "A" }, registration.AxisIds); Assert.Equal(new[] { "Q0" }, registration.OutputIds);
        await registration.Controller.DisposeAsync();
    }

    [Fact]
    public void MissingOrUnsupportedControllerId_FailsBeforeAnyDriverIsCreated()
    {
        using var files = new AxisControlConfigFixture(); var io = new IoConfigService(files.Directory);
        io.SaveInputs([]); io.SaveOutputs([]);
        var startup = new MotionStartupConfiguration(files.Service, io);
        Assert.Throws<IOException>(() => startup.Load());
        files.Service.Save([new() { AxisNo = 0, AxisName = "A", ControllerId = "Known", Type = "Test" }, new() { AxisNo = 1, AxisName = "B", ControllerId = "Unknown", Type = "Test" }]);
        var creates = 0;
        Assert.Throws<IOException>(() => startup.CreateRegistrations(new Dictionary<string, Func<ControllerConfiguration, IMotionController>>
        {
            ["Known"] = _ => { creates++; return new SimulationMotionController(); }
        }));
        Assert.Equal(0, creates);
    }
}
