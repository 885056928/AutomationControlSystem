using System.IO;
using Common.Logging;

namespace Tests;

public sealed class LogStorageCleanupTests
{
    [Fact]
    public void SerilogLogService_DeletesFoldersOutsideRetentionWindow()
    {
        var root = Path.Combine(Path.GetTempPath(), $"log-retention-tests-{Guid.NewGuid():N}");
        var oldDirectory = Path.Combine(root, "20260920");
        var recentDirectory = Path.Combine(root, "20260926");

        try
        {
            Directory.CreateDirectory(oldDirectory);
            Directory.CreateDirectory(recentDirectory);
            File.WriteAllText(Path.Combine(oldDirectory, "操作日志.log"), "old");
            File.WriteAllText(Path.Combine(recentDirectory, "操作日志.log"), "recent");

            using var service = new SerilogLogService(
                new LogStorageOptions(root, retentionDays: 2, maxSizeMb: 10),
                root,
                () => new DateTime(2026, 9, 27, 10, 0, 0));

            Assert.False(Directory.Exists(oldDirectory));
            Assert.True(Directory.Exists(recentDirectory));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void SerilogLogService_DeletesEarliestFilesWhenCapacityIsExceeded()
    {
        var root = Path.Combine(Path.GetTempPath(), $"log-capacity-tests-{Guid.NewGuid():N}");
        var oldestFile = Path.Combine(root, "20260926", "操作日志.log");
        var newerFile = Path.Combine(root, "20260927", "报警日志.log");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(oldestFile)!);
            Directory.CreateDirectory(Path.GetDirectoryName(newerFile)!);
            File.WriteAllBytes(oldestFile, new byte[700 * 1024]);
            File.WriteAllBytes(newerFile, new byte[700 * 1024]);
            File.SetLastWriteTimeUtc(oldestFile, new DateTime(2026, 9, 26, 8, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(newerFile, new DateTime(2026, 9, 27, 8, 0, 0, DateTimeKind.Utc));

            using var service = new SerilogLogService(
                new LogStorageOptions(root, retentionDays: 30, maxSizeMb: 1),
                root,
                () => new DateTime(2026, 9, 28, 10, 0, 0));

            Assert.False(File.Exists(oldestFile));
            Assert.True(File.Exists(newerFile));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
    [Fact]
    public void SerilogLogService_ApplyOptions_ChangesLogDirectoryImmediately()
    {
        var firstRoot = Path.Combine(Path.GetTempPath(), $"log-first-root-{Guid.NewGuid():N}");
        var secondRoot = Path.Combine(Path.GetTempPath(), $"log-second-root-{Guid.NewGuid():N}");
        var currentTime = new DateTime(2026, 9, 27, 10, 0, 0);

        try
        {
            using (var service = new SerilogLogService(
                       new LogStorageOptions(firstRoot, retentionDays: 30, maxSizeMb: 10),
                       firstRoot,
                       () => currentTime))
            {
                service.Operation("第一目录", "ConfigTest");
                service.ApplyOptions(new LogStorageOptions(secondRoot, retentionDays: 30, maxSizeMb: 10));
                service.Operation("第二目录", "ConfigTest");
            }

            Assert.Contains("第一目录", File.ReadAllText(Path.Combine(firstRoot, "20260927", "操作日志.log")));
            Assert.Contains("第二目录", File.ReadAllText(Path.Combine(secondRoot, "20260927", "操作日志.log")));
        }
        finally
        {
            if (Directory.Exists(firstRoot))
            {
                Directory.Delete(firstRoot, recursive: true);
            }

            if (Directory.Exists(secondRoot))
            {
                Directory.Delete(secondRoot, recursive: true);
            }
        }
    }
    [Fact]
    public void SerilogLogService_ApplyOptions_InvalidDirectory_PreservesPreviousLogger()
    {
        var root = Path.Combine(Path.GetTempPath(), $"log-rollback-tests-{Guid.NewGuid():N}");
        var invalidDirectory = Path.Combine(root, "not-a-directory");
        var currentTime = new DateTime(2026, 9, 27, 10, 0, 0);

        try
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(invalidDirectory, "blocking file");
            var initialOptions = new LogStorageOptions(root, retentionDays: 30, maxSizeMb: 10);

            using (var service = new SerilogLogService(initialOptions, root, () => currentTime))
            {
                service.Operation("写入前", "ConfigTest");
                Assert.Throws<IOException>(() => service.ApplyOptions(
                    new LogStorageOptions(invalidDirectory, retentionDays: 30, maxSizeMb: 10)));
                Assert.Same(initialOptions, service.Options);
                service.Operation("写入后", "ConfigTest");
            }

            var content = File.ReadAllText(Path.Combine(root, "20260927", "操作日志.log"));
            Assert.Contains("写入前", content);
            Assert.Contains("写入后", content);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }}
