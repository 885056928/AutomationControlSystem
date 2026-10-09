using System.IO;
using Windows.ViewModels;

namespace Tests;

public sealed class BatchManagementTests
{
    [Fact]
    public void BatchGear_HasClickHandlerAndWindowType()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Main", "Views", "MainWindow.xaml")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var xaml = File.ReadAllText(Path.Combine(directory.FullName, "Main", "Views", "MainWindow.xaml"));
        Assert.Contains("Click=\"OnOpenBatchManagementClick\"", xaml);
        Assert.NotNull(typeof(BatchManagementViewModel).Assembly.GetType("Windows.Views.BatchManagementWindow"));
    }
    [Fact]
    public async Task BatchWindow_OpensAndClosesWithoutSaving()
    {
        var directory = Path.Combine(Path.GetTempPath(), "batch-window-" + Guid.NewGuid().ToString("N"));
        try
        {
            await StaTestRunner.RunAsync(() =>
            {
                var service = new BasicConfig.Services.BasicConfigService(Path.Combine(directory, "SystemConfig.json"));
                var users = new FakeUserService();
                users.Authenticate("admin", "123456");
                var window = new Windows.Views.BatchManagementWindow(service, users) { Opacity = 0, ShowInTaskbar = false };
                Assert.Equal(System.Windows.WindowStyle.None, window.WindowStyle);
                Assert.True(window.AllowsTransparency);
                var frame = Assert.IsType<System.Windows.Controls.Border>(window.FindName("BatchWindowBorder"));
                Assert.Equal(new System.Windows.CornerRadius(12), frame.CornerRadius);
                var shown = false;
                window.Loaded += (_, _) => { shown = true; window.Close(); };
                window.ShowDialog();
                Assert.True(shown);
                Assert.False(window.IsSaved);
            });
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CreateBatch_OnlyExplicitAuthorizedSaveChangesConfiguration(bool allowed)
    {
        var directory = Path.Combine(Path.GetTempPath(), "batch-create-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new BasicConfig.Services.BasicConfigService(Path.Combine(directory, "SystemConfig.json"));
            var configuration = service.Load();
            configuration.Parameters.Single(p => p.Key == "WaferNumber").Value = "WAFER-001";
            configuration.Parameters.Single(p => p.Key == "TapeNumber").Value = "TAPE-001";
            service.Save(configuration);
            var original = File.ReadAllText(service.ConfigPath);
            var users = new FakeUserService();
            users.Authenticate(allowed ? "admin" : "operator", "123456");
            using var viewModel = new BatchManagementViewModel(service, users);
            viewModel.NewBatchNumber = " BATCH-001 ";
            Assert.Equal(original, File.ReadAllText(service.ConfigPath));
            viewModel.CreateBatchCommand.Execute(null);
            var loaded = service.Load();
            Assert.Equal(allowed ? "BATCH-001" : string.Empty, loaded.Parameters.Single(p => p.Key == "BatchNumber").Value);
            Assert.Equal("WAFER-001", loaded.Parameters.Single(p => p.Key == "WaferNumber").Value);
            Assert.Equal("TAPE-001", loaded.Parameters.Single(p => p.Key == "TapeNumber").Value);
            if (!allowed) Assert.Equal(original, File.ReadAllText(service.ConfigPath));
            if (allowed)
            {
                using var reopened = new BatchManagementViewModel(service, users);
                reopened.NewBatchNumber = "REPLACEMENT";
                Assert.False(reopened.CreateBatchCommand.CanExecute(null));
                reopened.CreateBatchCommand.Execute(null);
                Assert.Equal("BATCH-001", service.Load().Parameters.Single(p => p.Key == "BatchNumber").Value);
            }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
