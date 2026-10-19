using YK_Ethercat.Tool.ViewModels;

namespace Tests;

public sealed class YkAxisToolTests
{
    [Fact]
    public async Task AxisPage_ValidatesTargetAndReadsWithoutAutomaticCalls()
    {
        var session = new YkDiagnosticToolTests.FakeSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.AxisPage;
            Assert.Contains(vm.Menus, menu => menu.Id == "AxisControl" && menu.PageTemplateKey == "AxisPage");
            Assert.Equal(0, session.Executions);
            Assert.False(page.ReadPositionCommand.CanExecute(null));
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            page.AxisIndex = "not-an-axis";
            Assert.False(page.ReadPositionCommand.CanExecute(null));
            Assert.False(page.StopCommand.CanExecute(null));
            Assert.NotEmpty(page.AxisValidationMessage);
            page.AxisIndex = "7";
            await page.ReadPositionCommand.ExecuteAsync(null);
            Assert.Equal("Axis.ReadAxisActualPosition", session.LastKey);
            Assert.Equal("{\"axisIndex\":7}", session.LastJson);
            Assert.Equal("12.000", page.CurrentPosition);
            await page.ReadStatusCommand.ExecuteAsync(null);
            Assert.Equal("Axis.ReadAxisStatusBase", session.LastKey);
            Assert.Contains("power_on", page.StatusJson);
            page.AxisIndex = "8";
            Assert.Equal("--", page.CurrentPosition);
            Assert.Equal("尚未读取当前轴状态。", page.StatusJson);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.False(page.PowerOnCommand.CanExecute(null));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task AxisPage_ConfirmsCapturedTargetAndRoutesStopToSameAxis()
    {
        var session = new YkDiagnosticToolTests.FakeSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            var page = vm.AxisPage;
            page.AxisIndex = "3";
            await page.PowerOnCommand.ExecuteAsync(null);
            Assert.True(page.IsConfirmationPending);
            Assert.Equal(0, session.Executions);
            page.AxisIndex = "8";
            Assert.Equal("3", page.AxisIndex);
            page.CancelCommand.Execute(null);
            Assert.Equal(0, session.Executions);
            await page.PowerOnCommand.ExecuteAsync(null);
            await page.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal("Axis.PowerOn", session.LastKey);
            Assert.Equal("{\"axisIndex\":3}", session.LastJson);
            await page.PowerOffCommand.ExecuteAsync(null);
            Assert.Equal("Axis.PowerOff", session.LastKey);
            Assert.False(vm.IsConfirmationPending);
            await page.ClearAlarmCommand.ExecuteAsync(null);
            Assert.True(vm.IsConfirmationPending);
            await page.ConfirmCommand.ExecuteAsync(null);
            Assert.Equal("Axis.ClearAxisWarn", session.LastKey);
            await page.StopCommand.ExecuteAsync(null);
            Assert.Equal(3u, session.LastStoppedAxis);
            Assert.Contains("停止指令已发送", vm.StatusMessage);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }
    [Fact]
    public async Task AxisPage_StopRemainsAvailableWhileReadIsBusy()
    {
        var session = new YkDiagnosticToolTests.FakeSession { BlockExecution = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            vm.AxisPage.AxisIndex = "3";
            var reading = vm.AxisPage.ReadPositionCommand.ExecuteAsync(null);
            await session.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(vm.AxisPage.PowerOnCommand.CanExecute(null));
            Assert.True(vm.AxisPage.StopCommand.CanExecute(null));
            await vm.AxisPage.StopCommand.ExecuteAsync(null);
            Assert.Equal(3u, session.LastStoppedAxis);
            session.Release.Set();
            await reading;
            Assert.Equal("12.000", vm.AxisPage.CurrentPosition);
        }
        finally
        {
            session.Release.Set();
            await vm.ShutdownAsync();
        }
    }

}
