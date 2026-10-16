using BasicConfig.Services;
using Motion.Services;
using Pages.ViewModels;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class MotionConfigurationIdentityTests
{
    [Fact]
    public async Task ChangedAxisNumberOrController_CannotMatchOldConnection()
    {
        using var files = new AxisControlConfigFixture();
        files.Service.Save([new() { AxisNo = 7, AxisName = "A", ControllerId = "Card", Type = "Test" }]);
        var io = new IoConfigService(files.Directory);
        io.SaveInputs([]); io.SaveOutputs([new() { Id = "QA", Name = "Output", ControllerId = "Card" }]);
        var simulated = new SimulationMotionController([new() { AxisId = "A", AxisNo = 7 }],
            [new() { PointId = "QA", Direction = DigitalIoDirection.Output }]);
        var router = new ConfiguredMotionController(() => [new("Card", simulated, ["A"], ["QA"])]);
        var session = new MotionControlSessionViewModel(new MotionControlManager(router, new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var axes = new AxisControlViewModel(session, files.Service);
            using var outputs = new IoControlViewModel(session, io);
            await session.InitializeAsync();
            axes.SelectedConfiguredAxis = Assert.Single(axes.ConfiguredAxes);
            Assert.True(axes.EnableCommand.CanExecute(null));
            Assert.Equal("QA", Assert.Single(outputs.Outputs).RuntimePointId);
            files.Service.Save([new() { AxisNo = 8, AxisName = "A", ControllerId = "Card", Type = "Test" }]);
            await axes.RefreshCommand.ExecuteAsync(null);
            Assert.False(Assert.Single(axes.ConfiguredAxes).IsMapped);
            Assert.False(axes.EnableCommand.CanExecute(null));
            io.SaveOutputs([new() { Id = "QA", Name = "Output", ControllerId = "OtherCard" }]);
            await outputs.RefreshCommand.ExecuteAsync(null);
            Assert.Null(Assert.Single(outputs.Outputs).RuntimePointId);
            Assert.False(outputs.SetOutputOnCommand.CanExecute(null));
        }
        finally { await session.ShutdownAsync(); }
    }
}
