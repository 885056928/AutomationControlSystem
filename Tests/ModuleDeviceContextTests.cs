using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Main.Startup;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class ModuleDeviceContextTests
{
    [Fact]
    public async Task MainTreeAndStandaloneGroup_UseTheSuppliedContext()
    {
        var store = new RuntimeDataStore();
        await using var manager = new MotionControlManager(new SimulationMotionController(), store);
        var devices = new ModuleDeviceContext(manager);
        await using var modules = new ModuleCollection();
        var main = Assert.IsType<MainModule>(modules[ModuleNames.MainModule]);
        main.Initialize(modules, devices);
        Assert.All(modules.Values, module => Assert.Same(devices, module.Devices));
        Assert.All(modules.Values, module => Assert.True(module.IsRunning));

        await using var standalone = new FlipperModule();
        standalone.Initialize(devices);
        Assert.Same(devices, standalone.Devices);
        Assert.All(standalone.Modules.Values, module => Assert.Same(devices, module.Devices));
        Assert.Throws<InvalidOperationException>(() => standalone.Initialize(new ModuleDeviceContext()));

        store.Publish(new MotionRuntimeSnapshot
        {
            Axes = [new() { AxisId = "X", Position = 21 }],
            DigitalIo = new DigitalIoSnapshot { IsSupported = true, Points = [new() { PointId = "I0", Value = true }] }
        });
        Assert.Equal(21m, Assert.Single(standalone.Devices.Axes).Position);
        Assert.True(Assert.Single(main.Devices.IoPoints).Value);
        var child = standalone.Modules.Values.First();
        Assert.Equal(21m, child.FindAxis(" x ")?.Position);
        Assert.True(child.FindIoPoint(" i0 ")?.Value);
        Assert.Null(child.FindAxis("不存在"));
        Assert.Null(child.FindIoPoint(null));

        store.Publish(new MotionRuntimeSnapshot
        {
            Axes = [new() { AxisId = "X", Position = 42 }],
            DigitalIo = new DigitalIoSnapshot { Points = [new() { PointId = "I0" }, new() { PointId = "i0" }] }
        });
        Assert.Equal(42m, child.FindAxis("X")?.Position);
        Assert.Null(child.FindIoPoint("I0"));
    }

    [Fact]
    public async Task Loader_ExposesOnlyValvesAndTeachPointsMappedToTheConnectedDevices()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"module-devices-{Guid.NewGuid():N}");
        try
        {
            var io = new IoConfigService(directory);
            io.SaveInputs([IoConfig("I0"), IoConfig("I1"), IoConfig("I2")]);
            io.SaveOutputs([IoConfig("Q0", reverse: true), IoConfig("Q1")]);
            var valveConfig = new SolenoidValveConfigService(directory);
            valveConfig.Save([
                new() { Id = "V1", Name = "已映射", IsEnabled = true, OutputId = "Q0", ExtendedInputId = "I0", RetractedInputId = "I1", ExtendOn = true },
                new() { Id = "V2", Name = "未映射", IsEnabled = true, OutputId = "Q1", ExtendedInputId = "I0", RetractedInputId = "I2", ExtendOn = true },
                new() { Id = "V3", Name = "停用" }
            ]);
            var teachConfig = new TeachPointConfigService(Path.Combine(directory, TeachPointConfigService.FileName));
            teachConfig.EnsureCreated();
            var teachPoint = new TeachPointConfiguration
            {
                Name = "上料位", AxisName = "X", AxisNo = 1, ControllerId = "Simulation", Position = -12m,
                TimeoutSeconds = 15, Motion = new() { Velocity = 8m, Deceleration = 200m }
            };
            teachConfig.Save([teachPoint, teachPoint with { Name = "旧轴位置", AxisNo = 2 }], File.ReadAllText(teachConfig.ConfigPath));

            var controller = new SimulationMotionController(axes: [new() { AxisId = "X", AxisNo = 1, ControllerId = "Simulation" }],
                io: [IoState("I0", DigitalIoDirection.Input, true), IoState("I1", DigitalIoDirection.Input), IoState("Q0", DigitalIoDirection.Output)]);
            await using var manager = new MotionControlManager(controller, new RuntimeDataStore());
            await manager.ConnectAsync();

            var devices = new ModuleDeviceContextLoader(valves: valveConfig, io: io, teach: teachConfig).Load(manager);

            Assert.Same(manager, devices.Motion);
            Assert.Equal(3, devices.IoPoints.Count);
            Assert.Equal(1, Assert.Single(devices.Axes).AxisNo);
            Assert.Equal("V1", Assert.Single(devices.SolenoidValves).Key);
            var state = devices.SolenoidValves["v1"].ReadState(devices.Snapshot);
            Assert.True(state.Extended);
            Assert.True(state.Output);
            var point = Assert.Single(devices.TeachPoints).Value;
            Assert.Equal(AxisManualMotionMode.Absolute, point.Request.Mode);
            Assert.Equal(-12m, point.Request.Position);
            Assert.Equal(8m, point.Request.Motion?.Velocity);
            Assert.Equal(200m, point.Request.Motion?.Deceleration);
            Assert.Equal(TimeSpan.FromSeconds(15), point.Timeout);
            await using var module = new DebugModule();
            module.Initialize(devices);
            Assert.Same(devices.SolenoidValves["V1"], module.FindSolenoidValve(" v1 "));
            Assert.Same(point, module.FindTeachPoint(" 上料位 "));
            Assert.Null(module.FindSolenoidValve("V3"));
            Assert.Null(module.FindTeachPoint("旧轴位置"));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static IoPointConfiguration IoConfig(string id, bool reverse = false) => new()
    {
        Id = id, ControllerId = "Simulation", Reverse = reverse
    };

    private static DigitalIoRuntimeState IoState(string id, DigitalIoDirection direction, bool value = false) => new()
    {
        PointId = id, ControllerId = "Simulation", Direction = direction, Value = value
    };
}
