using System.IO;
using BasicConfig.Services;
using Main.Startup;
using Motion.Abstractions;
using Motion.Services;

namespace Tests;

public sealed class MotionStartupConfigurationTests
{
    [Fact]
    public void RepositoryMachineConfiguration_PassesStartupValidationWithoutRewriting()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "Main", "Config", "Machine"))) root = root.Parent;
        Assert.NotNull(root);
        var directory = Path.Combine(root.FullName, "Main", "Config", "Machine");
        var io = new IoConfigService(directory); var axes = new AxisConfigService(directory);
        var originals = new[] { axes.ConfigPath, io.InputConfigPath, io.OutputConfigPath }.ToDictionary(path => path, File.ReadAllBytes);
        var groups = new MotionStartupConfiguration(axes, io).Load();
        Assert.Contains(groups.SelectMany(group => group.Outputs), point => point.Id == "Q0002.16");
        foreach (var file in originals) Assert.Equal(file.Value, File.ReadAllBytes(file.Key));
    }

    [Fact]
    public void ImportedIoWithoutDisplayName_LoadsWithoutChangingItsAddressOrFile()
    {
        using var files = new AxisControlConfigFixture();
        files.Service.Save([]);
        var io = new IoConfigService(files.Directory);
        io.SaveInputs([new() { Id = "I0000.00", Name = "", ControllerId = "YK_Ethercat" }]);
        io.SaveOutputs([new() { Id = "Q0002.16", Name = "", Description = "编带清洁载带抽尘电磁阀", ControllerId = "YK_Ethercat" }]);
        var original = File.ReadAllBytes(io.OutputConfigPath);
        var group = Assert.Single(new MotionStartupConfiguration(files.Service, io).Load());
        Assert.Equal("I0000.00", Assert.Single(group.Inputs).Id);
        var output = Assert.Single(group.Outputs);
        Assert.Equal("Q0002.16", output.Id); Assert.Equal(string.Empty, output.Name);
        Assert.Equal(original, File.ReadAllBytes(io.OutputConfigPath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidIoAddressDiagnostics_IdentifyFileAndEntry(bool duplicate)
    {
        using var files = new AxisControlConfigFixture(); files.Service.Save([]);
        var io = new IoConfigService(files.Directory); io.SaveInputs([]);
        io.SaveOutputs([new() { Id = "Q0002.16", ControllerId = "YK_Ethercat" },
            new() { Id = duplicate ? "q0002.16" : "", ControllerId = "YK_Ethercat" }]);
        var error = Assert.Throws<IOException>(() => new MotionStartupConfiguration(files.Service, io).Load());
        Assert.Contains(io.OutputConfigPath, error.Message);
        Assert.Contains("第 2 项", error.Message);
        Assert.Contains(duplicate ? "重复编号" : "编号为空", error.Message);
        if (duplicate) Assert.Contains("q0002.16", error.Message);
    }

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
