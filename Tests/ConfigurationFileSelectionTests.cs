using System.IO;
using BasicConfig.Services;
using Tool.ViewModels;

namespace Tests;

public sealed class ConfigurationFileSelectionTests
{
    [Theory]
    [InlineData("输入IO")]
    [InlineData("输出IO")]
    public void IoEditor_LoadSaveAndDeleteUseExactSelectedFile(string direction)
    {
        var directory = Path.Combine(Path.GetTempPath(), "io-file-selection-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new IoConfigService(directory);
            service.LoadInputs(); service.LoadOutputs();
            var canonical = direction == "输入IO" ? service.InputConfigPath : service.OutputConfigPath;
            var original = File.ReadAllText(canonical);
            var custom = Path.Combine(directory, "CustomIo.json");
            File.Copy(canonical, custom);
            var vm = new IoConfigViewModel(directory) { SelectedDirection = direction, ConfigFilePath = custom };
            vm.LoadCommand.Execute(null);
            Assert.Equal(custom, vm.LoadedPath);
            vm.EditCommand.Execute(null);
            vm.ConfigFilePath = canonical;
            Assert.Equal(custom, vm.ConfigFilePath);
            vm.Draft!.Description = "不保存";
            vm.CancelCommand.Execute(null);
            Assert.Equal(original, File.ReadAllText(custom));
            vm.ConfigFilePath = canonical;
            vm.EditCommand.Execute(null); vm.Draft!.Description = "自定义文件"; vm.SaveCommand.Execute(null);
            Assert.Equal(custom, vm.LoadedPath); Assert.Equal(custom, vm.ConfigFilePath);
            Assert.Contains("自定义文件", vm.Points[0].Description);
            Assert.Equal(original, File.ReadAllText(canonical));
            vm.DeleteCommand.Execute(null); vm.ConfirmDeleteCommand.Execute(null);
            Assert.Empty(vm.Points); Assert.Equal(original, File.ReadAllText(canonical));
            vm.ConfigFilePath = service.OutputConfigPath; vm.LoadCommand.Execute(null);
            Assert.Equal("输出IO", vm.SelectedDirection);
            Assert.Equal(service.OutputConfigPath, vm.LoadedPath);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void AxisEditor_LoadSaveAndDeleteUseExactSelectedFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-file-selection-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisConfigService(directory); service.Load();
            var original = File.ReadAllText(service.ConfigPath);
            var custom = Path.Combine(directory, "CustomAxes.json"); File.Copy(service.ConfigPath, custom);
            var vm = new AxisConfigViewModel(directory) { ConfigFilePath = custom };
            vm.LoadCommand.Execute(null); Assert.Equal(custom, vm.LoadedPath);
            vm.EditCommand.Execute(null); vm.ConfigFilePath = service.ConfigPath;
            Assert.Equal(custom, vm.ConfigFilePath);
            vm.Draft!.Description = "不保存"; vm.CancelCommand.Execute(null);
            Assert.Equal(original, File.ReadAllText(custom));
            vm.ConfigFilePath = service.ConfigPath;
            vm.EditCommand.Execute(null); vm.Draft!.Description = "自定义轴文件"; vm.SaveCommand.Execute(null);
            Assert.Equal(custom, vm.LoadedPath); Assert.Equal(custom, vm.ConfigFilePath);
            Assert.Equal("自定义轴文件", vm.Axes[0].Description);
            Assert.Equal(original, File.ReadAllText(service.ConfigPath));
            vm.DeleteCommand.Execute(null); vm.ConfirmDeleteCommand.Execute(null);
            Assert.Empty(vm.Axes); Assert.Equal(original, File.ReadAllText(service.ConfigPath));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
    [Fact]
    public void Editors_RejectWrongConfigurationWithoutWritingFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "wrong-config-file-" + Guid.NewGuid().ToString("N"));
        try
        {
            var io = new IoConfigService(directory); io.LoadInputs();
            var axis = new AxisConfigService(directory); axis.Load();
            var ioText = File.ReadAllText(io.InputConfigPath);
            var axisText = File.ReadAllText(axis.ConfigPath);
            var ioVm = new IoConfigViewModel(directory) { ConfigFilePath = axis.ConfigPath };
            ioVm.LoadCommand.Execute(null);
            Assert.Empty(ioVm.Points);
            Assert.False(ioVm.AddCommand.CanExecute(null));
            Assert.Contains("不是有效", ioVm.StatusMessage);
            var axisVm = new AxisConfigViewModel(directory) { ConfigFilePath = io.InputConfigPath };
            axisVm.LoadCommand.Execute(null);
            Assert.Empty(axisVm.Axes);
            Assert.False(axisVm.AddCommand.CanExecute(null));
            Assert.Contains("不是有效", axisVm.StatusMessage);
            Assert.Equal(ioText, File.ReadAllText(io.InputConfigPath));
            Assert.Equal(axisText, File.ReadAllText(axis.ConfigPath));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

}
