using System.IO;
using Motion.Services;
using Pages.Models;
using Pages.ViewModels;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class AxisControlWorkspaceTests
{
    [Fact]
    public void SignalStates_DistinguishOffFromUnavailableAndUnconfirmed()
    {
        var row = new ConfiguredAxis
        {
            Configuration = new() { AxisNo = 0, AxisName = "X", Type = "Simulation" },
            Runtime = new() { AxisId = "X", PositiveLimit = true, NegativeLimit = false, OriginSignal = null },
            IsStateConfirmed = true
        };
        Assert.True(row.PositiveLimit); Assert.False(row.NegativeLimit); Assert.Null(row.OriginSignal);
        var unknown = row with { IsStateConfirmed = false };
        Assert.Null(unknown.PositiveLimit); Assert.Null(unknown.NegativeLimit); Assert.Null(unknown.IsHomed);
    }

    [Fact]
    public async Task VelocityMotion_ReadsRunningStateAndStopsWithoutInventingPosition()
    {
        var manager = new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore());
        await using (manager)
        {
            await manager.ConnectAsync(); await manager.EnableAxisAsync("X", true);
            Assert.True((await manager.MoveVelocityAsync("X", 15)).Success);
            var state = manager.RuntimeDataStore.Current.Axes.Single(axis => axis.AxisId == "X");
            Assert.True(state.IsMoving); Assert.Equal(15m, state.Velocity); Assert.Equal(0m, state.Position);
            Assert.True((await manager.MoveVelocityAsync("X", -8)).Success);
            Assert.Equal(-8m, manager.RuntimeDataStore.Current.Axes.Single(axis => axis.AxisId == "X").Velocity);
            Assert.False((await manager.MoveVelocityAsync("X", 0)).Success);
            await manager.StopAsync("X");
            state = manager.RuntimeDataStore.Current.Axes.Single(axis => axis.AxisId == "X");
            Assert.False(state.IsMoving); Assert.Equal(0m, state.Velocity);
            await manager.EmergencyStopAsync();
            Assert.False((await manager.MoveVelocityAsync("X", 15)).Success);
        }
    }

    [Fact]
    public async Task WindowLogs_RecordInputsAndResultsAndExportOnlyCurrentVisibleEntries()
    {
        using var files = new AxisControlConfigFixture();
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new AxisControlViewModel(session, files.Service);
            await vm.ConnectCommand.ExecuteAsync(null);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
            await vm.EnableCommand.ExecuteAsync(null);
            vm.ClearLogsCommand.Execute(null); Assert.Empty(vm.OperationLogs);
            Assert.False(vm.ExportLogsCommand.CanExecute(null));
            vm.Velocity = "7"; await vm.MoveVelocityNegativeCommand.ExecuteAsync(null);
            Assert.Equal(-7m, vm.SelectedAxis!.Velocity);
            Assert.Equal(2, vm.OperationLogs.Count);
            Assert.Contains("X", vm.OperationLogs[0]); Assert.Contains("7", vm.OperationLogs[0]);
            Assert.Contains("速度运动", vm.OperationLogs[1]);
            await vm.StopCommand.ExecuteAsync(null);
            vm.TargetPosition = "bad"; await vm.MoveAbsoluteCommand.ExecuteAsync(null);
            Assert.Contains("bad", vm.OperationLogs[^2]); Assert.Contains(Language.Services.LanguageManager.GetString("Motion_InvalidNumbers"), vm.OperationLogs[^1]);
            var expected = vm.OperationLogs.ToArray();
            var path = Path.Combine(files.Directory, "current-axis-log.txt");
            await vm.ExportLogsCommand.ExecuteAsync(path);
            Assert.Equal(expected, File.ReadAllLines(path));
            Assert.Equal(string.Join(Environment.NewLine, expected), vm.LogText);
            Assert.Equal(expected, vm.OperationLogs);
            await vm.ExportLogsCommand.ExecuteAsync(files.Directory);
            Assert.NotEmpty(vm.LogFeedback); Assert.Equal(expected, vm.OperationLogs);
            vm.ClearLogsCommand.Execute(null); Assert.Empty(vm.OperationLogs); Assert.Equal(string.Empty, vm.LogText);
            await vm.HomeCommand.ExecuteAsync(null);
            await vm.ExportLogsCommand.ExecuteAsync(path);
            Assert.Equal(vm.OperationLogs, File.ReadAllLines(path));
            Assert.Equal(2, vm.OperationLogs.Count);
        }
        finally { await session.ShutdownAsync(); }
    }

    [Fact]
    public async Task UnsupportedVelocityAndReadFailure_AreRecordedAsFailures()
    {
        using var files = new AxisControlConfigFixture();
        files.Service.Save([new() { AxisNo = 42, AxisName = "42", Type = "Test" }]);
        var controller = new MotionControllerBaseTests.TestController();
        var session = new MotionControlSessionViewModel(new MotionControlManager(controller, new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new AxisControlViewModel(session, files.Service);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes[0];
            await vm.ConnectCommand.ExecuteAsync(null); await vm.EnableCommand.ExecuteAsync(null);
            vm.ClearLogsCommand.Execute(null);
            await vm.MoveVelocityPositiveCommand.ExecuteAsync(null);
            Assert.Contains("不支持", vm.OperationLogs[^1]); Assert.True(session.IsStateConfirmed);
            controller.FailIoRead = true;
            await vm.MoveAbsoluteCommand.ExecuteAsync(null);
            Assert.Contains("read failed", vm.OperationLogs[^1]); Assert.False(session.IsStateConfirmed);
            Assert.False(vm.MoveVelocityPositiveCommand.CanExecute(null));
        }
        finally { await session.ShutdownAsync(); }
    }
}
