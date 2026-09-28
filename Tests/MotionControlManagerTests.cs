using Motion.Services;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class MotionControlManagerTests
{
    [Fact]
    public async Task Manager_PublishesControllerStateToRuntimeData()
    {
        var store = new RuntimeDataStore();
        await using var controller = new SimulationMotionController();
        await using var manager = new MotionControlManager(controller, store);

        var connectResult = await manager.ConnectAsync();
        var enableResult = await manager.EnableAxisAsync("X", enabled: true);
        var moveResult = await manager.MoveAbsoluteAsync("X", position: 120, velocity: 25);

        Assert.True(connectResult.Success);
        Assert.True(enableResult.Success);
        Assert.True(moveResult.Success);
        Assert.Equal(MotionConnectionState.Connected, store.Current.ConnectionState);

        var xAxis = store.Current.Axes.Single(axis => axis.AxisId == "X");
        Assert.True(xAxis.IsEnabled);
        Assert.Equal(120, xAxis.Position);

        await manager.EmergencyStopAsync();

        Assert.True(store.Current.EmergencyStopActive);
        Assert.All(store.Current.Axes, axis => Assert.False(axis.IsMoving));
    }
}