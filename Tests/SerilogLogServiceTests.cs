using System.IO;
using Common.Logging;

namespace Tests;

public sealed class SerilogLogServiceTests
{
    [Fact]
    public void SerilogLogService_WritesFiveCategoryFilesWithUserAndContent()
    {
        var root = Path.Combine(Path.GetTempPath(), $"serilog-log-tests-{Guid.NewGuid():N}");
        var currentTime = new DateTime(2026, 9, 27, 10, 30, 0);

        try
        {
            using (var service = new SerilogLogService(root, () => currentTime))
            {
                service.SetCurrentUser("tester");
                service.Operation("操作测试", "Test");
                service.Alarm("报警测试", "Test");
                service.Debug("调试测试", "Test");
                service.Communication("通讯测试", "Test");
                service.Process("流程测试", "Test");
            }

            var directory = Path.Combine(root, "Logs", "20260927");
            var expectedFiles = new[]
            {
                "操作日志.log",
                "报警日志.log",
                "调试日志.log",
                "通讯日志.log",
                "流程日志.log"
            };

            foreach (var fileName in expectedFiles)
            {
                var filePath = Path.Combine(directory, fileName);
                Assert.True(File.Exists(filePath));
                var content = File.ReadAllText(filePath);
                Assert.Contains("tester", content);
                Assert.Contains("[Test]", content);
                Assert.Contains("测试", content);
            }

            using var queryService = new SerilogLogService(root, () => currentTime);
            var entries = queryService.Query(currentTime, LogCategory.Operation);
            Assert.Single(entries);
            Assert.Equal("tester", entries[0].User);
            Assert.Contains("操作测试", entries[0].Message);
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
    public void SerilogLogService_CreatesNewDailyDirectoryWhenDateChanges()
    {
        var root = Path.Combine(Path.GetTempPath(), $"serilog-rotation-tests-{Guid.NewGuid():N}");
        var currentTime = new DateTime(2026, 9, 27, 23, 59, 0);

        try
        {
            using (var service = new SerilogLogService(root, () => currentTime))
            {
                service.Operation("第一天", "RotationTest");

                currentTime = currentTime.AddMinutes(2);
                service.Operation("第二天", "RotationTest");
            }

            var firstDayFiles = Directory.GetFiles(Path.Combine(root, "Logs", "20260927"));
            var secondDayFiles = Directory.GetFiles(Path.Combine(root, "Logs", "20260928"));

            Assert.Equal(5, firstDayFiles.Length);
            Assert.Equal(5, secondDayFiles.Length);
            Assert.Contains("第一天", File.ReadAllText(Path.Combine(root, "Logs", "20260927", "操作日志.log")));
            Assert.Contains("第二天", File.ReadAllText(Path.Combine(root, "Logs", "20260928", "操作日志.log")));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}