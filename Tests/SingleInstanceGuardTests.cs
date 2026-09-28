using System.Diagnostics;
using Main.Startup;

namespace Tests;

public sealed class SingleInstanceGuardTests
{
    [Fact]
    public void DuplicateInstance_IsRejectedUntilFirstInstanceExits()
    {
        var name = $"Local\\AutomationControlSystem.Tests.{Guid.NewGuid():N}";
        var first = SingleInstanceGuard.TryAcquire(name);
        Assert.NotNull(first);
        try
        {
            using var duplicate = SingleInstanceGuard.TryAcquire(name);
            Assert.Null(duplicate);
        }
        finally { first.Dispose(); }

        using var restarted = SingleInstanceGuard.TryAcquire(name);
        Assert.NotNull(restarted);
    }

    [Fact]
    public async Task ConcurrentStartup_AdmitsExactlyOneInstance()
    {
        var name = $"Local\\AutomationControlSystem.Tests.{Guid.NewGuid():N}";
        var instances = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => SingleInstanceGuard.TryAcquire(name))));
        try { Assert.Single(instances, instance => instance is not null); }
        finally { foreach (var instance in instances) instance?.Dispose(); }
    }

    [Fact]
    public async Task OtherProcess_IsDetectedAndCrashDoesNotLeaveAStaleLock()
    {
        var name = $"Local\\AutomationControlSystem.Tests.{Guid.NewGuid():N}";
        var startInfo = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add("$created = $false; $mutex = [System.Threading.Mutex]::new($false, $env:ACS_TEST_MUTEX, [ref]$created); [Console]::WriteLine('ready'); [Console]::Out.Flush(); [Console]::ReadLine() | Out-Null; $mutex.Dispose()");
        startInfo.Environment["ACS_TEST_MUTEX"] = name;
        using var process = Process.Start(startInfo)!;
        try
        {
            Assert.Equal("ready", await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15)));
            using var duplicate = SingleInstanceGuard.TryAcquire(name);
            Assert.Null(duplicate);
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            using var restarted = SingleInstanceGuard.TryAcquire(name);
            Assert.NotNull(restarted);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }
}
