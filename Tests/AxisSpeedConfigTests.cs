using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;

namespace Tests;

public sealed class AxisSpeedConfigTests
{
    [Fact]
    public void Initialization_CreatesOneFilePerAxisAndPreservesSavedValues()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-speeds-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            var axes = new[] { new AxisConfiguration { AxisNo = 0, AxisName = "X" }, new AxisConfiguration { AxisNo = 7, AxisName = "Y" } };
            service.EnsureCreated(axes);
            Assert.Equal(2, Directory.GetFiles(service.DirectoryPath, "*.json").Length);
            var speed = service.Load(axes[1]);
            Assert.Equal(7, speed.AxisNo); Assert.Equal("Y", speed.AxisName);
            Assert.Equal(100m, speed.HomeVelocity); Assert.Equal(10m, speed.HomeLowVelocity);
            Assert.Equal(100m, speed.RelativeVelocity); Assert.Equal(100m, speed.AbsoluteVelocity); Assert.Equal(100m, speed.JogVelocity);
            foreach (var motion in new AxisMotionConfiguration[] { speed.Relative, speed.Absolute, speed.Velocity })
            {
                Assert.Equal(100m, motion.Velocity); Assert.Equal(0m, motion.StartVelocity); Assert.Equal(0m, motion.StopVelocity);
                Assert.Equal(10000m, motion.Acceleration); Assert.Equal(10000m, motion.Deceleration);
                Assert.Equal(1000000m, motion.AccelerationJerk); Assert.Equal(1000000m, motion.DecelerationJerk);
            }
            Assert.Equal(10000m, speed.Home.Acceleration); Assert.Equal(1000000m, speed.Home.Jerk);
            Assert.Null(speed.Home.Mode); Assert.Null(speed.Home.ClearPositionAfterHome);
            speed.HomeVelocity = 5; speed.HomeLowVelocity = 1; speed.RelativeVelocity = 10; speed.AbsoluteVelocity = 20; speed.JogVelocity = 2;
            service.Save(speed);
            var original = File.ReadAllText(service.GetConfigPath("Y"));
            service.EnsureCreated(axes);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath("Y")));
            Assert.Equal(20m, service.Load(axes[1]).AbsoluteVelocity);
            Assert.Equal(100m, service.Load(axes[0]).AbsoluteVelocity);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void InvalidSpeedsAndDamagedOrMismatchedFilesAreNotOverwritten()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-speeds-invalid-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            var axis = new AxisConfiguration { AxisNo = 2, AxisName = "Z" };
            var speed = service.Load(axis);
            var original = File.ReadAllText(service.GetConfigPath("Z"));
            speed.JogVelocity = 0;
            Assert.Throws<ArgumentException>(() => service.Save(speed));
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath("Z")));
            speed.JogVelocity = -1;
            Assert.Throws<ArgumentException>(() => service.Save(speed));
            File.WriteAllText(service.GetConfigPath("Z"), "{broken");
            Assert.Throws<IOException>(() => service.Load(axis));
            Assert.Equal("{broken", File.ReadAllText(service.GetConfigPath("Z")));
            File.WriteAllText(service.GetConfigPath("Z"), "{\"AxisNo\":3,\"AxisName\":\"Other\"}");
            Assert.Throws<IOException>(() => service.Load(axis));
            Assert.Contains("Other", File.ReadAllText(service.GetConfigPath("Z")));
            Assert.Throws<ArgumentException>(() => service.EnsureCreated([axis, axis]));
            Assert.Throws<ArgumentException>(() => service.GetConfigPath("../X"));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void HomeParameters_RoundTripSevenFieldsAndRejectInvalidAcceleration()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-home-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "HomeAxis" };
            var speed = service.Load(axis);
            Assert.Null(speed.Home.Mode); Assert.Null(speed.Home.ClearPositionAfterHome);
            speed.Home = new() { Mode = 35, SearchVelocity = 12, CrawlVelocity = 2, Acceleration = 100, Jerk = 0, Offset = -5, ClearPositionAfterHome = true };
            service.Save(speed);
            var saved = File.ReadAllText(service.GetConfigPath("HomeAxis"));
            using var json = System.Text.Json.JsonDocument.Parse(saved);
            Assert.Equal(7, json.RootElement.GetProperty("Home").EnumerateObject().Count());
            Assert.False(json.RootElement.TryGetProperty("HomeVelocity", out _));
            Assert.False(json.RootElement.TryGetProperty("HomeLowVelocity", out _));
            var loaded = service.Load(axis);
            Assert.Equal(35, loaded.Home.Mode); Assert.Equal(12m, loaded.Home.SearchVelocity);
            Assert.Equal(2m, loaded.Home.CrawlVelocity); Assert.Equal(100m, loaded.Home.Acceleration);
            Assert.Equal(0m, loaded.Home.Jerk); Assert.Equal(-5m, loaded.Home.Offset);
            Assert.True(loaded.Home.ClearPositionAfterHome);
            loaded.Home.Acceleration = 0;
            Assert.Throws<ArgumentException>(() => service.Save(loaded));
            Assert.Equal(saved, File.ReadAllText(service.GetConfigPath("HomeAxis")));
            loaded.Home = null!;
            Assert.Throws<ArgumentException>(() => service.Save(loaded));
            Assert.Equal(saved, File.ReadAllText(service.GetConfigPath("HomeAxis")));
            File.WriteAllText(service.GetConfigPath("HomeAxis"), "{\"AxisNo\":1,\"AxisName\":\"HomeAxis\",\"Home\":null}");
            Assert.Throws<IOException>(() => service.Load(axis));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("\"HomeVelocity\":8,\"HomeLowVelocity\":2")]
    [InlineData("\"HomeVelocity\":8,\"HomeLowVelocity\":2,\"Home\":{\"SearchVelocity\":9}")]
    [InlineData("\"Home\":{\"SearchVelocity\":9},\"HomeVelocity\":8,\"HomeLowVelocity\":2")]
    public void LegacyHomeSpeeds_LoadWithoutRewritingAndNestedValuesTakePrecedence(string fields)
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-home-legacy-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            Directory.CreateDirectory(service.DirectoryPath);
            var original = "{\"AxisNo\":1,\"AxisName\":\"X\"," + fields + "}";
            File.WriteAllText(service.GetConfigPath("X"), original);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "X" };
            var loaded = service.Load(axis);
            Assert.Equal(fields.Contains("SearchVelocity") ? 9m : 8m, loaded.Home.SearchVelocity);
            Assert.Equal(2m, loaded.Home.CrawlVelocity);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath("X")));
            service.Save(loaded);
            Assert.DoesNotContain("HomeVelocity", File.ReadAllText(service.GetConfigPath("X")));
            Assert.Equal(2m, service.Load(axis).Home.CrawlVelocity);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void RelativeParameters_RoundTripAndRejectInvalidValuesWithoutWriting()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-relative-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "X" };
            var speed = service.Load(axis);
            speed.Relative = new() { Velocity = 20, StartVelocity = 0, StopVelocity = 0, Acceleration = 100, Deceleration = 80, AccelerationJerk = 500, DecelerationJerk = 0 };
            service.Save(speed);
            var saved = File.ReadAllText(service.GetConfigPath("X"));
            using var json = System.Text.Json.JsonDocument.Parse(saved);
            Assert.Equal(7, json.RootElement.GetProperty("Relative").EnumerateObject().Count());
            Assert.False(json.RootElement.TryGetProperty("RelativeVelocity", out _));
            var loaded = service.Load(axis);
            Assert.Equal(20m, loaded.Relative.Velocity); Assert.Equal(0m, loaded.Relative.StartVelocity);
            Assert.Equal(0m, loaded.Relative.StopVelocity); Assert.Equal(100m, loaded.Relative.Acceleration);
            Assert.Equal(80m, loaded.Relative.Deceleration); Assert.Equal(500m, loaded.Relative.AccelerationJerk);
            Assert.Equal(0m, loaded.Relative.DecelerationJerk);
            foreach (var change in new Action<AxisRelativeMotionConfiguration>[]
            {
                value => value.Velocity = 0, value => value.StartVelocity = -1, value => value.StopVelocity = -1,
                value => value.Acceleration = 0, value => value.Deceleration = -1,
                value => value.AccelerationJerk = -1, value => value.DecelerationJerk = -1
            })
            {
                loaded = service.Load(axis); change(loaded.Relative);
                Assert.Throws<ArgumentException>(() => service.Save(loaded));
                Assert.Equal(saved, File.ReadAllText(service.GetConfigPath("X")));
            }
            loaded.Relative = null!;
            Assert.Throws<ArgumentException>(() => service.Save(loaded));
            File.WriteAllText(service.GetConfigPath("X"), "{\"AxisNo\":1,\"AxisName\":\"X\",\"Relative\":null}");
            Assert.Throws<IOException>(() => service.Load(axis));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("\"RelativeVelocity\":8", 8)]
    [InlineData("\"RelativeVelocity\":8,\"Relative\":{\"Velocity\":9}", 9)]
    [InlineData("\"Relative\":{\"Velocity\":9},\"RelativeVelocity\":8", 9)]
    public void LegacyRelativeVelocity_LoadsWithoutRewritingAndNewValuesWin(string fields, int expected)
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-relative-legacy-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            Directory.CreateDirectory(service.DirectoryPath);
            var original = "{\"AxisNo\":1,\"AxisName\":\"X\"," + fields + "}";
            File.WriteAllText(service.GetConfigPath("X"), original);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "X" };
            var loaded = service.Load(axis);
            Assert.Equal((decimal)expected, loaded.Relative.Velocity);
            Assert.Null(loaded.Relative.Acceleration);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath("X")));
            service.Save(loaded);
            Assert.DoesNotContain("RelativeVelocity", File.ReadAllText(service.GetConfigPath("X")));
            Assert.Equal((decimal)expected, service.Load(axis).Relative.Velocity);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void AbsoluteParameters_RoundTripAndRejectInvalidValuesWithoutWriting()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-absolute-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "X" };
            var speed = service.Load(axis);
            speed.Relative.Velocity = 7;
            speed.Absolute = new() { Velocity = 20, StartVelocity = 0, StopVelocity = 0, Acceleration = 100, Deceleration = 80, AccelerationJerk = 500, DecelerationJerk = 0 };
            service.Save(speed);
            var saved = File.ReadAllText(service.GetConfigPath("X"));
            using var json = System.Text.Json.JsonDocument.Parse(saved);
            Assert.Equal(7, json.RootElement.GetProperty("Absolute").EnumerateObject().Count());
            Assert.False(json.RootElement.TryGetProperty("AbsoluteVelocity", out _));
            var loaded = service.Load(axis);
            Assert.Equal(7m, loaded.Relative.Velocity);
            Assert.NotSame(loaded.Relative, loaded.Absolute);
            Assert.Equal(20m, loaded.Absolute.Velocity); Assert.Equal(0m, loaded.Absolute.StartVelocity);
            Assert.Equal(0m, loaded.Absolute.StopVelocity); Assert.Equal(100m, loaded.Absolute.Acceleration);
            Assert.Equal(80m, loaded.Absolute.Deceleration); Assert.Equal(500m, loaded.Absolute.AccelerationJerk);
            Assert.Equal(0m, loaded.Absolute.DecelerationJerk);
            foreach (var change in new Action<AxisMotionConfiguration>[]
            {
                value => value.Velocity = 0, value => value.StartVelocity = -1, value => value.StopVelocity = -1,
                value => value.Acceleration = 0, value => value.Deceleration = -1,
                value => value.AccelerationJerk = -1, value => value.DecelerationJerk = -1
            })
            {
                loaded = service.Load(axis); change(loaded.Absolute);
                Assert.Throws<ArgumentException>(() => service.Save(loaded));
                Assert.Equal(saved, File.ReadAllText(service.GetConfigPath("X")));
            }
            loaded.Absolute = null!;
            Assert.Throws<ArgumentException>(() => service.Save(loaded));
            File.WriteAllText(service.GetConfigPath("X"), "{\"AxisNo\":1,\"AxisName\":\"X\",\"Absolute\":null}");
            Assert.Throws<IOException>(() => service.Load(axis));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData("\"AbsoluteVelocity\":8", 8)]
    [InlineData("\"AbsoluteVelocity\":8,\"Absolute\":{\"Velocity\":9}", 9)]
    [InlineData("\"Absolute\":{\"Velocity\":9},\"AbsoluteVelocity\":8", 9)]
    public void LegacyAbsoluteVelocity_LoadsWithoutRewritingAndNewValuesWin(string fields, int expected)
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-absolute-legacy-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            Directory.CreateDirectory(service.DirectoryPath);
            var original = "{\"AxisNo\":1,\"AxisName\":\"X\"," + fields + "}";
            File.WriteAllText(service.GetConfigPath("X"), original);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "X" };
            var loaded = service.Load(axis);
            Assert.Equal((decimal)expected, loaded.Absolute.Velocity);
            Assert.Null(loaded.Absolute.Acceleration);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath("X")));
            service.Save(loaded);
            Assert.DoesNotContain("AbsoluteVelocity", File.ReadAllText(service.GetConfigPath("X")));
            Assert.Equal((decimal)expected, service.Load(axis).Absolute.Velocity);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void VelocityParameters_RoundTripAndRejectInvalidValuesWithoutWriting()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-velocity-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "X" };
            var speed = service.Load(axis);
            speed.Relative.Velocity = 7;
            speed.Absolute.Velocity = 9;
            speed.JogVelocity = 3;
            speed.Velocity = new() { Velocity = 20, StartVelocity = 0, StopVelocity = 0, Acceleration = 100, Deceleration = 80, AccelerationJerk = 500, DecelerationJerk = 0 };
            service.Save(speed);
            var saved = File.ReadAllText(service.GetConfigPath("X"));
            using var json = System.Text.Json.JsonDocument.Parse(saved);
            Assert.Equal(7, json.RootElement.GetProperty("Velocity").EnumerateObject().Count());
            Assert.Equal(7m, speed.Relative.Velocity);
            var loaded = service.Load(axis);
            Assert.Equal(7m, loaded.Relative.Velocity);
            Assert.NotSame(loaded.Relative, loaded.Velocity);
            Assert.NotSame(loaded.Absolute, loaded.Velocity);
            Assert.Equal(9m, loaded.Absolute.Velocity);
            Assert.Equal(3m, loaded.JogVelocity);
            Assert.Equal(20m, loaded.Velocity.Velocity); Assert.Equal(0m, loaded.Velocity.StartVelocity);
            Assert.Equal(0m, loaded.Velocity.StopVelocity); Assert.Equal(100m, loaded.Velocity.Acceleration);
            Assert.Equal(80m, loaded.Velocity.Deceleration); Assert.Equal(500m, loaded.Velocity.AccelerationJerk);
            Assert.Equal(0m, loaded.Velocity.DecelerationJerk);
            foreach (var change in new Action<AxisMotionConfiguration>[]
            {
                value => value.Velocity = 0, value => value.StartVelocity = -1, value => value.StopVelocity = -1,
                value => value.Acceleration = 0, value => value.Deceleration = -1,
                value => value.AccelerationJerk = -1, value => value.DecelerationJerk = -1
            })
            {
                loaded = service.Load(axis); change(loaded.Velocity);
                Assert.Throws<ArgumentException>(() => service.Save(loaded));
                Assert.Equal(saved, File.ReadAllText(service.GetConfigPath("X")));
            }
            loaded.Velocity = null!;
            Assert.Throws<ArgumentException>(() => service.Save(loaded));
            File.WriteAllText(service.GetConfigPath("X"), "{\"AxisNo\":1,\"AxisName\":\"X\",\"Velocity\":null}");
            Assert.Throws<IOException>(() => service.Load(axis));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void OldFileWithoutVelocitySection_ReadsUnconfiguredWithoutRewriting()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-velocity-old-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            Directory.CreateDirectory(service.DirectoryPath);
            var original = "{\"AxisNo\":1,\"AxisName\":\"X\",\"RelativeVelocity\":7,\"AbsoluteVelocity\":9,\"JogVelocity\":3}";
            File.WriteAllText(service.GetConfigPath("X"), original);
            var loaded = service.Load(new() { AxisNo = 1, AxisName = "X" });
            Assert.Null(loaded.Velocity.Velocity); Assert.Null(loaded.Velocity.StartVelocity);
            Assert.Null(loaded.Velocity.StopVelocity); Assert.Null(loaded.Velocity.Acceleration);
            Assert.Null(loaded.Velocity.Deceleration); Assert.Null(loaded.Velocity.AccelerationJerk);
            Assert.Null(loaded.Velocity.DecelerationJerk);
            Assert.Equal(7m, loaded.Relative.Velocity); Assert.Equal(9m, loaded.Absolute.Velocity);
            Assert.Equal(3m, loaded.JogVelocity);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath("X")));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void NamedFiles_MigrateLegacyOnlyWhenNeededAndPreserveConflictingFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-named-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            Directory.CreateDirectory(service.DirectoryPath);
            var legacy = Path.Combine(service.DirectoryPath, "Axis7Speed.json");
            var original = "{\"AxisNo\":7,\"AxisName\":\"Y\",\"RelativeVelocity\":12}";
            File.WriteAllText(legacy, original);
            var axis = new AxisConfiguration { AxisNo = 7, AxisName = "Y" };
            var loaded = service.Load(axis);
            Assert.Equal(Path.Combine(service.DirectoryPath, "YSpeed.json"), service.GetConfigPath("Y"));
            Assert.Equal(12m, loaded.Relative.Velocity);
            Assert.Equal(original, File.ReadAllText(legacy));
            loaded.Relative.Velocity = 15; service.Save(loaded);
            Assert.Equal(15m, service.Load(axis).Relative.Velocity);
            Assert.Equal(original, File.ReadAllText(legacy));
            loaded.AxisNo = 9;
            var saved = File.ReadAllText(service.GetConfigPath("Y"));
            Assert.Throws<IOException>(() => service.Save(loaded));
            Assert.Equal(saved, File.ReadAllText(service.GetConfigPath("Y")));
            File.WriteAllText(legacy, "broken");
            Assert.Equal(15m, service.Load(axis).Relative.Velocity);
            File.WriteAllText(service.GetConfigPath("Y"), "broken-new");
            Assert.Throws<IOException>(() => service.Load(axis));
            Assert.Equal("broken-new", File.ReadAllText(service.GetConfigPath("Y")));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void InvalidNamesAndLegacyIdentityAreRejectedWithoutCreatingNamedFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-named-invalid-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisSpeedConfigService(directory);
            foreach (var name in new[] { "", "../X", "X/Y", "X:Y" })
                Assert.Throws<ArgumentException>(() => service.GetConfigPath(name));
            Assert.Throws<ArgumentException>(() => service.EnsureCreated([
                new() { AxisNo = 1, AxisName = "X" }, new() { AxisNo = 2, AxisName = "x" }
            ]));
            Assert.False(Directory.Exists(service.DirectoryPath));
            Directory.CreateDirectory(service.DirectoryPath);
            var legacy = Path.Combine(service.DirectoryPath, "Axis7Speed.json");
            var original = "{\"AxisNo\":8,\"AxisName\":\"Y\",\"RelativeVelocity\":12}";
            File.WriteAllText(legacy, original);
            Assert.Throws<IOException>(() => service.Load(new() { AxisNo = 7, AxisName = "Y" }));
            Assert.False(File.Exists(service.GetConfigPath("Y")));
            Assert.Equal(original, File.ReadAllText(legacy));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void SourceFiles_CoverCurrentAxisListExactly()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "Main", "Config"))) root = root.Parent;
        Assert.NotNull(root);
        var directory = Path.Combine(root.FullName, "Main", "Config", "Machine");
        var axes = new AxisConfigService(directory).Load();
        var service = new AxisSpeedConfigService(directory);
        Assert.Equal(axes.Count, Directory.GetFiles(service.DirectoryPath, "*.json").Length);
        foreach (var axis in axes)
        {
            Assert.True(File.Exists(service.GetConfigPath(axis.AxisName)));
            var speed = service.Load(axis);
            Assert.Equal(axis.AxisNo, speed.AxisNo); Assert.Equal(axis.AxisName, speed.AxisName);
        }
    }
}
