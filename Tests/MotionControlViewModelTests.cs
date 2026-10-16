using Motion.Services;
using Pages.ViewModels;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class MotionControlViewModelTests
{
    [Fact]
    public async Task Pages_ShareConnectionIoAndEmergencyState()
    {
        var manager = new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore());
        var session = new MotionControlSessionViewModel(manager, new FakeUserService(), null);
        using var axes = new AxisControlConfigFixture();
        using var axis = new AxisControlViewModel(session, axes.Service);
        axis.SelectedConfiguredAxis = axis.ConfiguredAxes[0];
        using var config = new IoControlConfigFixture();
        using var io = new IoControlViewModel(session, config.Service);
        Assert.False(session.IsConnected);
        await axis.ConnectCommand.ExecuteAsync(null);
        Assert.True(session.IsConnected);
        Assert.Equal(3, axis.Axes.Count);
        Assert.Equal(8, io.Outputs.Count);
        await axis.EnableCommand.ExecuteAsync(null);
        axis.TargetPosition = "-12";
        axis.Velocity = "5";
        await axis.MoveAbsoluteCommand.ExecuteAsync(null);
        Assert.Equal(-12, axis.SelectedAxis!.Position);
        await io.SetOutputOnCommand.ExecuteAsync(null);
        Assert.True(io.SelectedOutput!.Value);
        await io.EmergencyStopCommand.ExecuteAsync(null);
        Assert.False(axis.MoveAbsoluteCommand.CanExecute(null));
        Assert.False(io.SetOutputOffCommand.CanExecute(null));
        Assert.True(axis.StopCommand.CanExecute(null));
        await session.ShutdownAsync();
        await session.ShutdownAsync();
    }

    [Fact]
    public async Task Axis_InvalidValuesAndRevokedPermissionDoNotSendCommands()
    {
        var users = new FakeUserService();
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), users, null);
        using var axes = new AxisControlConfigFixture();
        using var axis = new AxisControlViewModel(session, axes.Service);
        axis.SelectedConfiguredAxis = axis.ConfiguredAxes[0];
        await axis.ConnectCommand.ExecuteAsync(null);
        await axis.EnableCommand.ExecuteAsync(null);
        axis.TargetPosition = "bad";
        await axis.MoveAbsoluteCommand.ExecuteAsync(null);
        Assert.Equal(0, axis.SelectedAxis!.Position);
        Assert.Equal(Language.Services.LanguageManager.GetString("Motion_InvalidNumbers"), session.StatusMessage);
        axis.TargetPosition = "10";
        axis.Velocity = "0";
        await axis.MoveAbsoluteCommand.ExecuteAsync(null);
        Assert.Equal(0, axis.SelectedAxis.Position);
        Assert.Equal(Language.Services.LanguageManager.GetString("Motion_InvalidNumbers"), session.StatusMessage);
        users.SignOut();
        axis.RefreshAccess();
        Assert.False(axis.HomeCommand.CanExecute(null));
        await axis.HomeCommand.ExecuteAsync(null);
        Assert.False(axis.SelectedAxis!.IsHomed);
        await session.ShutdownAsync();
    }
}
