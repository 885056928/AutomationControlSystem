using System.IO;
using System.Reflection;
using Common.Logging;
using Common.Persistence;

namespace Tests;

public sealed class P1SafetyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"p1-safety-{Guid.NewGuid():N}");

    public P1SafetyTests() => Directory.CreateDirectory(_root);

    [Theory]
    [InlineData("{broken", false)]
    [InlineData("null", false)]
    [InlineData("", false)]
    [InlineData("{broken", true)]
    [InlineData("null", true)]
    public void InvalidConfiguration_IsReportedAndPreserved(string content, bool legacy)
    {
        var target = Path.Combine(_root, "config.json");
        var source = legacy ? Path.Combine(_root, "legacy.json") : target;
        File.WriteAllText(source, content);
        var store = new JsonFileStore<Document>(target, legacy ? source : null);

        var error = Assert.Throws<IOException>(() => store.Load());

        Assert.Contains(source, error.Message);
        Assert.Equal(content, File.ReadAllText(source));
        if (legacy) Assert.False(File.Exists(target));
    }

    [Fact]
    public void MissingConfiguration_StillCreatesDefaults()
    {
        var store = new JsonFileStore<Document>(Path.Combine(_root, "config.json"));
        Assert.Equal(7, store.Load(() => new Document { Value = 7 }).Value);
        Assert.Equal(7, store.Load().Value);
    }

    [Fact]
    public void ParameterEditors_ReportCorruptConfigurationWithoutOverwritingIt()
    {
        var path = Path.Combine(_root, "config.json");
        File.WriteAllText(path, "{broken");
        using var device = new BasicConfig.ViewModels.DeviceParametersViewModel(
            new BasicConfig.Services.BasicConfigService(path));
        using var recipe = new RecipeConfig.ViewModels.RecipeParametersViewModel(
            new RecipeConfig.Services.RecipeConfigService(path));

        Assert.False(string.IsNullOrWhiteSpace(device.StatusMessage));
        Assert.False(string.IsNullOrWhiteSpace(recipe.StatusMessage));
        Assert.Equal("{broken", File.ReadAllText(path));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    public void Cleanup_PreservesUnrelatedFilesAndNestedDirectories(int retentionDays)
    {
        var day = Directory.CreateDirectory(Path.Combine(_root, "20260920")).FullName;
        var nested = Directory.CreateDirectory(Path.Combine(day, "backup")).FullName;
        var unrelated = new[] { Path.Combine(day, "data.json"), Path.Combine(day, "other.log"),
            Path.Combine(nested, "操作日志.log"), Path.Combine(_root, "root.log") };
        foreach (var path in unrelated) File.WriteAllBytes(path, new byte[1100 * 1024]);
        var owned = Path.Combine(day, "操作日志.log");
        File.WriteAllBytes(owned, new byte[1100 * 1024]);

        using var service = new SerilogLogService(new LogStorageOptions(_root, retentionDays, 1),
            _root, () => new DateTime(2026, 9, 28));

        Assert.False(File.Exists(owned));
        foreach (var path in unrelated) Assert.Equal(1100 * 1024, new FileInfo(path).Length);
    }

    [Fact]
    public void RotationFailure_KeepsPreviousLoggerAndRecovers()
    {
        var now = new DateTime(2026, 9, 27, 10, 0, 0);
        var callback = typeof(SerilogLogService).GetMethod("OnRotationTimer", BindingFlags.NonPublic | BindingFlags.Instance)!;
        using (var service = new SerilogLogService(new LogStorageOptions(_root, 30, 10), _root, () => now))
        {
            service.Operation("before");
            now = now.AddDays(1);
            var blocked = Path.Combine(_root, "20260928");
            File.WriteAllText(blocked, "blocking file");
            callback.Invoke(service, new object?[] { null });
            service.Operation("during failure");
            File.Delete(blocked);
            callback.Invoke(service, new object?[] { null });
            service.Operation("recovered");
        }
        Assert.Contains("during failure", File.ReadAllText(Path.Combine(_root, "20260927", "操作日志.log")));
        Assert.Contains("recovered", File.ReadAllText(Path.Combine(_root, "20260928", "操作日志.log")));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    public sealed class Document
    {
        public int Value { get; set; }
    }
}
