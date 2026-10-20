using System.Reflection;
using System.Text.Json;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

public sealed class YkIoPointToolTests
{
    [Fact]
    public async Task SequenceNumbers_RemainContinuousAfterRemoveAndRescanWithoutChangingAddresses()
    {
        var session = new YkIoToolTests.IoSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await YkIoToolTests.ConnectAndScan(vm, session);
            var page = vm.IoPage;
            Assert.Equal(Enumerable.Range(1, 8), page.InputPoints.Select(point => point.SequenceNumber));
            Assert.Equal(Enumerable.Range(1, 8), page.OutputPoints.Select(point => point.SequenceNumber));
            var retained = page.OutputPoints[3];
            var removed = page.OutputPoints[2];
            page.RemovePointCommand.Execute(removed);
            Assert.Equal(Enumerable.Range(1, 7), page.OutputPoints.Select(point => point.SequenceNumber));
            Assert.Same(retained, page.OutputPoints[2]);
            Assert.Equal(3u, retained.BitOffset);
            Assert.Equal(9u, retained.ByteIndex);
            Assert.Equal(Enumerable.Range(1, 8), page.InputPoints.Select(point => point.SequenceNumber));
            await page.ScanHardwareCommand.ExecuteAsync(null);
            Assert.Equal(Enumerable.Range(1, 8), page.OutputPoints.Select(point => point.SequenceNumber));
            Assert.Same(retained, page.OutputPoints[2]);
            Assert.Equal(removed.BitOffset, page.OutputPoints[^1].BitOffset);
            Assert.All(session.Calls, call => Assert.DoesNotContain("Write", call.Key));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task FailedPointWrite_ClearsOnlyItsOwnSnapshotAndDoesNotRetry()
    {
        var session = new YkIoToolTests.IoSession { IgnoreWrite = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            await YkIoToolTests.ConnectAndScan(vm, session);
            Invoke(page, "SetPageActive", true);
            await Poll(page);
            Assert.True(page.OutputPoints[1].State);
            await page.TogglePointOutputCommand.ExecuteAsync(page.OutputPoints[2]);
            Assert.Null(page.OutputPoints[2].State);
            Assert.False(page.OutputPoints[0].State);
            Assert.Contains("回读与目标值不一致", vm.StatusMessage);
            Assert.Equal(1, session.Calls.Count(call => call.Key == "Io.WriteOutputBit"));
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Poll_ReadsEachScannedAddressExactlyOncePerRound()
    {
        var session = new YkIoToolTests.IoSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            await YkIoToolTests.ConnectAndScan(vm, session);
            Invoke(vm.IoPage, "SetPageActive", true);
            await Poll(vm.IoPage);
            Assert.Equal(16, session.Calls.Count);
            Assert.Equal(16, session.Calls.Select(call => (call.Key, call.Json)).Distinct().Count());
            Assert.False(session.RequestsOverlapped);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task RemovedPoint_IgnoresInFlightResultAndRescanCreatesFreshSnapshot()
    {
        var session = new YkIoToolTests.IoSession { BlockReadKey = "Io.ReadInputBit" };
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            await YkIoToolTests.ConnectAndScan(vm, session);
            var old = page.InputPoints[0];
            Invoke(page, "SetPageActive", true);
            var polling = Poll(page);
            await session.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            page.RemovePointCommand.Execute(old);
            session.ReadRelease.Set();
            await polling;
            Assert.DoesNotContain(old, page.InputPoints);
            await page.ScanHardwareCommand.ExecuteAsync(null);
            var replacement = page.InputPoints.Single(point => point.ByteIndex == old.ByteIndex && point.BitOffset == old.BitOffset);
            Assert.Null(old.State);
            Assert.Null(replacement.State);
        }
        finally
        {
            session.ReadRelease.Set();
            await vm.ShutdownAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PointToggle_WaitsForPollingAndDoesNotWriteAfterShutdown(bool shutdown)
    {
        var session = new YkIoToolTests.IoSession { BlockReadKey = "Io.ReadInputBit" };
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            await YkIoToolTests.ConnectAndScan(vm, session);
            var point = page.OutputPoints[2];
            Invoke(page, "SetPageActive", true);
            var polling = Poll(page);
            await session.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(page.TogglePointOutputCommand.CanExecute(point));
            var toggling = page.TogglePointOutputCommand.ExecuteAsync(point);
            Assert.False(page.RemovePointCommand.CanExecute(point));
            Assert.False(page.ScanHardwareCommand.CanExecute(null));
            var closing = shutdown ? vm.ShutdownAsync() : Task.CompletedTask;
            session.ReadRelease.Set();
            await polling;
            await toggling;
            await closing;
            Assert.False(session.RequestsOverlapped);
            Assert.Equal(shutdown ? 0 : 1, session.Calls.Count(call => call.Key == "Io.WriteOutputBit"));
            if (!shutdown) Assert.True(point.State);
        }
        finally
        {
            if (!session.Disposed) session.ReadRelease.Set();
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Poll_ScannedPointsClearOnDisconnectAndRetainList()
    {
        var session = new YkIoToolTests.IoSession { Output = 4 };
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            await YkIoToolTests.ConnectAndScan(vm, session);
            Invoke(page, "SetPageActive", true);
            await Poll(page);
            Assert.True(page.InputPoints[7].State);
            Assert.True(page.OutputPoints[2].State);
            Assert.Equal(16, session.Calls.Count);
            Assert.False(session.RequestsOverlapped);
            Invoke(page, "SetPageActive", false);
            await Poll(page);
            Assert.Equal(16, session.Calls.Count);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.Null(page.InputPoints[7].State);
            Assert.Null(page.OutputPoints[2].State);
            Assert.Equal(8, page.InputPoints.Count);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task TogglePoint_UsesCapturedAddressAndActualReadAndNeverWritesOtherPoints()
    {
        var session = new YkIoToolTests.IoSession { Output = 0 };
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            await YkIoToolTests.ConnectAndScan(vm, session);
            var point = page.OutputPoints[2];
            await page.TogglePointOutputCommand.ExecuteAsync(point);
            Assert.True(point.State);
            Assert.Equal(new[] { "Io.ReadOutputBit", "Io.WriteOutputBit", "Io.ReadOutputBit" }, session.Calls.Select(call => call.Key));
            Assert.All(session.Calls, call =>
            {
                using var json = JsonDocument.Parse(call.Json);
                Assert.Equal(9u, json.RootElement.GetProperty("byteIndex").GetUInt32());
                Assert.Equal(2u, json.RootElement.GetProperty("bitOffset").GetUInt32());
            });
            page.RemovePointCommand.Execute(point);
            Assert.False(page.TogglePointOutputCommand.CanExecute(point));
            Assert.False(vm.IsConfirmationPending);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    private static Task Poll(IoViewModel page) => (Task)Invoke(page, "ReadAutomaticallyAsync")!;
    private static object? Invoke(IoViewModel page, string method, params object[] args) => typeof(IoViewModel)
        .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, args);
}
