using Motion.Abstractions;
using Motion.Services;
using RunTimeData.Models;

namespace Tests;

public sealed class SimulationDigitalIoTests
{
    [Fact]
    public async Task Simulation_UsesBaseAndReadsWrittenOutput()
    {
        await using var controller = new SimulationMotionController();
        Assert.IsAssignableFrom<MotionControllerBase>(controller);
        Assert.False((await controller.WriteDigitalOutputAsync("DO0", true)).Success);
        await controller.ConnectAsync();
        var io = await controller.ReadDigitalIoAsync();
        Assert.True(io.IsSupported);
        Assert.Equal(8, io.Points.Count(p => p.Direction == DigitalIoDirection.Input));
        Assert.Equal(8, io.Points.Count(p => p.Direction == DigitalIoDirection.Output));
        Assert.False((await controller.WriteDigitalOutputAsync("DI0", true)).Success);
        Assert.False((await controller.WriteDigitalOutputAsync("missing", true)).Success);
        Assert.True((await controller.WriteDigitalOutputAsync("DO0", true)).Success);
        Assert.True((await controller.ReadDigitalIoAsync()).Points.Single(p => p.PointId == "DO0").Value);
        await controller.EmergencyStopAsync();
        Assert.False((await controller.WriteDigitalOutputAsync("DO0", false)).Success);
    }

    [Fact]
    public async Task Simulation_AcceptsSparseAxesAndCustomIo()
    {
        await using var controller = new SimulationMotionController(
            [new AxisRuntimeState { AxisId = "7" }, new AxisRuntimeState { AxisId = "42" }],
            [new DigitalIoRuntimeState { PointId = "OUT99", Direction = DigitalIoDirection.Output }]);
        await controller.ConnectAsync();
        Assert.Equal(2, (await controller.ReadSnapshotAsync()).Axes.Count);
        Assert.Single((await controller.ReadDigitalIoAsync()).Points);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => controller.WriteDigitalOutputAsync("OUT99", true, new CancellationToken(true)));
        Assert.False((await controller.ReadDigitalIoAsync()).Points[0].Value);
    }
}
