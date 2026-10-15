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
            Assert.Null(speed.HomeVelocity); Assert.Null(speed.HomeLowVelocity);
            Assert.Null(speed.RelativeVelocity); Assert.Null(speed.AbsoluteVelocity); Assert.Null(speed.JogVelocity);
            speed.HomeVelocity = 5; speed.HomeLowVelocity = 1; speed.RelativeVelocity = 10; speed.AbsoluteVelocity = 20; speed.JogVelocity = 2;
            service.Save(speed);
            var original = File.ReadAllText(service.GetConfigPath(7));
            service.EnsureCreated(axes);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath(7)));
            Assert.Equal(20m, service.Load(axes[1]).AbsoluteVelocity);
            Assert.Null(service.Load(axes[0]).AbsoluteVelocity);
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
            var original = File.ReadAllText(service.GetConfigPath(2));
            speed.JogVelocity = 0;
            Assert.Throws<ArgumentException>(() => service.Save(speed));
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath(2)));
            speed.JogVelocity = -1;
            Assert.Throws<ArgumentException>(() => service.Save(speed));
            File.WriteAllText(service.GetConfigPath(2), "{broken");
            Assert.Throws<IOException>(() => service.Load(axis));
            Assert.Equal("{broken", File.ReadAllText(service.GetConfigPath(2)));
            File.WriteAllText(service.GetConfigPath(2), "{\"AxisNo\":3,\"AxisName\":\"Other\"}");
            Assert.Throws<IOException>(() => service.Load(axis));
            Assert.Contains("Other", File.ReadAllText(service.GetConfigPath(2)));
            Assert.Throws<ArgumentException>(() => service.EnsureCreated([axis, axis]));
            Assert.Throws<ArgumentOutOfRangeException>(() => service.GetConfigPath(-1));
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
            var saved = File.ReadAllText(service.GetConfigPath(1));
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
            Assert.Equal(saved, File.ReadAllText(service.GetConfigPath(1)));
            loaded.Home = null!;
            Assert.Throws<ArgumentException>(() => service.Save(loaded));
            Assert.Equal(saved, File.ReadAllText(service.GetConfigPath(1)));
            File.WriteAllText(service.GetConfigPath(1), "{\"AxisNo\":1,\"AxisName\":\"HomeAxis\",\"Home\":null}");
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
            File.WriteAllText(service.GetConfigPath(1), original);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "X" };
            var loaded = service.Load(axis);
            Assert.Equal(fields.Contains("SearchVelocity") ? 9m : 8m, loaded.Home.SearchVelocity);
            Assert.Equal(2m, loaded.Home.CrawlVelocity);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath(1)));
            service.Save(loaded);
            Assert.DoesNotContain("HomeVelocity", File.ReadAllText(service.GetConfigPath(1)));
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
            var saved = File.ReadAllText(service.GetConfigPath(1));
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
                Assert.Equal(saved, File.ReadAllText(service.GetConfigPath(1)));
            }
            loaded.Relative = null!;
            Assert.Throws<ArgumentException>(() => service.Save(loaded));
            File.WriteAllText(service.GetConfigPath(1), "{\"AxisNo\":1,\"AxisName\":\"X\",\"Relative\":null}");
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
            File.WriteAllText(service.GetConfigPath(1), original);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "X" };
            var loaded = service.Load(axis);
            Assert.Equal((decimal)expected, loaded.Relative.Velocity);
            Assert.Null(loaded.Relative.Acceleration);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath(1)));
            service.Save(loaded);
            Assert.DoesNotContain("RelativeVelocity", File.ReadAllText(service.GetConfigPath(1)));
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
            var saved = File.ReadAllText(service.GetConfigPath(1));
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
                Assert.Equal(saved, File.ReadAllText(service.GetConfigPath(1)));
            }
            loaded.Absolute = null!;
            Assert.Throws<ArgumentException>(() => service.Save(loaded));
            File.WriteAllText(service.GetConfigPath(1), "{\"AxisNo\":1,\"AxisName\":\"X\",\"Absolute\":null}");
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
            File.WriteAllText(service.GetConfigPath(1), original);
            var axis = new AxisConfiguration { AxisNo = 1, AxisName = "X" };
            var loaded = service.Load(axis);
            Assert.Equal((decimal)expected, loaded.Absolute.Velocity);
            Assert.Null(loaded.Absolute.Acceleration);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath(1)));
            service.Save(loaded);
            Assert.DoesNotContain("AbsoluteVelocity", File.ReadAllText(service.GetConfigPath(1)));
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
            var saved = File.ReadAllText(service.GetConfigPath(1));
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
                Assert.Equal(saved, File.ReadAllText(service.GetConfigPath(1)));
            }
            loaded.Velocity = null!;
            Assert.Throws<ArgumentException>(() => service.Save(loaded));
            File.WriteAllText(service.GetConfigPath(1), "{\"AxisNo\":1,\"AxisName\":\"X\",\"Velocity\":null}");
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
            File.WriteAllText(service.GetConfigPath(1), original);
            var loaded = service.Load(new() { AxisNo = 1, AxisName = "X" });
            Assert.Null(loaded.Velocity.Velocity); Assert.Null(loaded.Velocity.StartVelocity);
            Assert.Null(loaded.Velocity.StopVelocity); Assert.Null(loaded.Velocity.Acceleration);
            Assert.Null(loaded.Velocity.Deceleration); Assert.Null(loaded.Velocity.AccelerationJerk);
            Assert.Null(loaded.Velocity.DecelerationJerk);
            Assert.Equal(7m, loaded.Relative.Velocity); Assert.Equal(9m, loaded.Absolute.Velocity);
            Assert.Equal(3m, loaded.JogVelocity);
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath(1)));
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
            Assert.True(File.Exists(service.GetConfigPath(axis.AxisNo)));
            var speed = service.Load(axis);
            Assert.Equal(axis.AxisNo, speed.AxisNo); Assert.Equal(axis.AxisName, speed.AxisName);
        }
    }
}
