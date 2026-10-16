using System.IO;
using System.Text.Json;
using BasicConfig.Models;
using BasicConfig.Services;
using Tool.ViewModels;

namespace Tests;

public sealed class ControllerIdConfigTests
{
    [Fact]
    public void LegacyFiles_LoadWithoutRewritingAndPersistControllerIdOnSave()
    {
        var directory = Path.Combine(Path.GetTempPath(), "controller-id-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var axes = new AxisConfigService(directory); var io = new IoConfigService(directory);
            const string oldAxis = "[{\"AxisNo\":0,\"AxisName\":\"X\",\"Type\":\"Test\"}]";
            const string oldIo = "[{\"ID\":\"I0\",\"Name\":\"Input\"}]";
            File.WriteAllText(axes.ConfigPath, oldAxis); File.WriteAllText(io.InputConfigPath, oldIo); File.WriteAllText(io.OutputConfigPath, oldIo);
            var axis = Assert.Single(axes.Load()); var input = Assert.Single(io.LoadInputs()); var output = Assert.Single(io.LoadOutputs());
            Assert.Equal(string.Empty, axis.ControllerId); Assert.Equal(string.Empty, input.ControllerId); Assert.Equal(string.Empty, output.ControllerId);
            Assert.Equal(oldAxis, File.ReadAllText(axes.ConfigPath)); Assert.Equal(oldIo, File.ReadAllText(io.InputConfigPath)); Assert.Equal(oldIo, File.ReadAllText(io.OutputConfigPath));
            axis.ControllerId = "YK_Main"; input.ControllerId = "Remote_IO"; output.ControllerId = "YK_Main";
            axes.Save([axis]); io.SaveInputs([input]); io.SaveOutputs([output]);
            Assert.Equal("YK_Main", Assert.Single(axes.Load()).ControllerId); Assert.Equal("Remote_IO", Assert.Single(io.LoadInputs()).ControllerId); Assert.Equal("YK_Main", Assert.Single(io.LoadOutputs()).ControllerId);
            foreach (var path in new[] { axes.ConfigPath, io.InputConfigPath, io.OutputConfigPath })
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                Assert.True(document.RootElement[0].TryGetProperty("ControllerId", out _));
                Assert.False(document.RootElement[0].TryGetProperty("controllerId", out _));
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void AxisEditor_ControllerIdSurvivesDraftSaveCancelAndDeletionOfOtherAxis()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-controller-editor-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisConfigService(directory);
            service.Save([new() { AxisNo = 0, AxisName = "X", Type = "Test", ControllerId = "Card_A" }, new() { AxisNo = 1, AxisName = "Y", Type = "Test", ControllerId = "Card_B" }]);
            var vm = new AxisConfigViewModel(directory); vm.LoadCommand.Execute(null);
            vm.SearchText = "card_b"; Assert.Equal("Y", Assert.Single(vm.AxesView.Cast<AxisConfiguration>()).AxisName);
            vm.EditCommand.Execute(null); Assert.Equal("Card_B", vm.Draft!.ControllerId);
            vm.Draft.ControllerId = "Discarded"; vm.CancelCommand.Execute(null); Assert.Equal("Card_B", service.Load()[1].ControllerId);
            vm.EditCommand.Execute(null); vm.Draft!.ControllerId = "Card_C"; vm.SaveCommand.Execute(null);
            Assert.False(vm.IsEditing); Assert.Equal("Card_C", service.Load()[1].ControllerId); Assert.Equal("Card_A", service.Load()[0].ControllerId);
            vm.ClearSearchCommand.Execute(null); vm.SelectedAxis = vm.Axes.Single(axis => axis.AxisNo == 0);
            vm.DeleteCommand.Execute(null); vm.ConfirmDeleteCommand.Execute(null);
            Assert.Equal("Card_C", Assert.Single(service.Load()).ControllerId);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("输入IO")]
    [InlineData("输出IO")]
    public void IoEditor_ControllerIdSurvivesDraftSaveCancelAndDeletionOfOtherPoint(string direction)
    {
        var directory = Path.Combine(Path.GetTempPath(), "io-controller-editor-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new IoConfigService(directory);
            List<IoPointConfiguration> points = [new() { Id = "0", Name = "First", ControllerId = "Card_A" }, new() { Id = "1", Name = "Second", ControllerId = "Card_B" }];
            service.SaveInputs(points); service.SaveOutputs(points);
            var otherPath = direction == "输入IO" ? service.OutputConfigPath : service.InputConfigPath;
            var otherText = File.ReadAllText(otherPath);
            var vm = new IoConfigViewModel(directory) { SelectedDirection = direction }; vm.LoadCommand.Execute(null);
            vm.SearchText = "card_b"; Assert.Equal("Second", Assert.Single(vm.PointsView.Cast<IoPointConfiguration>()).Name);
            vm.EditCommand.Execute(null); Assert.Equal("Card_B", vm.Draft!.ControllerId);
            vm.Draft.ControllerId = "Discarded"; vm.CancelCommand.Execute(null);
            vm.LoadCommand.Execute(null); Assert.Equal("Card_B", vm.SelectedPoint!.ControllerId);
            vm.EditCommand.Execute(null); vm.Draft!.ControllerId = "Card_C"; vm.SaveCommand.Execute(null);
            Assert.False(vm.IsEditing); Assert.Equal("Card_C", vm.Points[1].ControllerId); Assert.Equal("Card_A", vm.Points[0].ControllerId);
            vm.ClearSearchCommand.Execute(null); vm.SelectedPoint = vm.Points[0];
            vm.DeleteCommand.Execute(null); vm.ConfirmDeleteCommand.Execute(null);
            Assert.Equal("Card_C", Assert.Single(vm.Points).ControllerId); Assert.Equal(otherText, File.ReadAllText(otherPath));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
