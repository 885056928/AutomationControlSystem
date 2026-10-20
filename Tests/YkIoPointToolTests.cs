using System.Reflection;
using System.Text.Json;
using YK_Ethercat.Tool.ViewModels;

namespace Tests;

public sealed class YkIoPointToolTests
{
    [Fact]
    public async Task FailedPointWrite_ClearsOnlyItsOwnSnapshotAndDoesNotRetry()
    {
        var session = new YkIoToolTests.IoSession { IgnoreWrite = true };
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            page.AddOutputCommand.Execute(null);
            page.OutputBitOffset = "2";
            page.AddOutputCommand.Execute(null);
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Invoke(page, "SetPageActive", true);
            await Poll(page);
            Assert.All(page.OutputPoints, point => Assert.False(point.State));
            await page.TogglePointOutputCommand.ExecuteAsync(page.OutputPoints[1]);
            Assert.Null(page.OutputPoints[1].State);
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
    public async Task Poll_ReusesQuickReadsForTheSameRegisteredAddresses()
    {
        var session = new YkIoToolTests.IoSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            vm.IoPage.AddInputCommand.Execute(null);
            vm.IoPage.AddOutputCommand.Execute(null);
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Invoke(vm.IoPage, "SetPageActive", true);
            await Poll(vm.IoPage);
            Assert.Equal(2, session.Calls.Count);
            Assert.Equal(vm.IoPage.InputState, vm.IoPage.InputPoints[0].State);
            Assert.Equal(vm.IoPage.OutputState, vm.IoPage.OutputPoints[0].State);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task RemovedPoint_IgnoresInFlightResultEvenWhenSameAddressIsAddedAgain()
    {
        var session = new YkIoToolTests.IoSession { BlockReadKey = "Io.ReadInputBit" };
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            page.AddInputCommand.Execute(null);
            var old = page.InputPoints[0];
            page.InputByteIndex = "invalid";
            page.OutputByteIndex = "invalid";
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Invoke(page, "SetPageActive", true);
            var polling = Poll(page);
            await session.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            page.RemovePointCommand.Execute(old);
            page.InputByteIndex = "0";
            page.AddInputCommand.Execute(null);
            var replacement = Assert.Single(page.InputPoints);
            session.ReadRelease.Set();
            await polling;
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
            page.OutputByteIndex = "9";
            page.OutputBitOffset = "2";
            page.AddOutputCommand.Execute(null);
            var point = page.OutputPoints[0];
            page.OutputByteIndex = "6";
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Invoke(page, "SetPageActive", true);
            var polling = Poll(page);
            await session.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(page.TogglePointOutputCommand.CanExecute(point));
            var toggling = page.TogglePointOutputCommand.ExecuteAsync(point);
            Assert.False(page.RemovePointCommand.CanExecute(point));
            Assert.False(page.AddInputCommand.CanExecute(null));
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
    public async Task Add_OfflineValidatesAddressesDeduplicatesPerDirectionAndDoesNotCallSdk()
    {
        var session = new YkIoToolTests.IoSession();
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            page.InputByteIndex = "4";
            page.InputBitOffset = "7";
            page.AddInputCommand.Execute(null);
            var point = Assert.Single(page.InputPoints);
            Assert.Equal(4u, point.ByteIndex);
            Assert.Equal(7u, point.BitOffset);
            Assert.Null(point.State);
            Assert.False(page.AddInputCommand.CanExecute(null));
            page.AddInputCommand.Execute(null);
            Assert.Single(page.InputPoints);
            page.OutputByteIndex = "4";
            page.OutputBitOffset = "7";
            page.AddOutputCommand.Execute(null);
            Assert.Single(page.OutputPoints);
            Assert.False(page.TogglePointOutputCommand.CanExecute(point));
            page.InputBitOffset = "8";
            Assert.False(page.AddInputCommand.CanExecute(null));
            page.InputByteIndex = "-1";
            Assert.False(page.AddInputCommand.CanExecute(null));
            Assert.Empty(session.Calls);
            page.RemovePointCommand.Execute(point);
            Assert.Empty(page.InputPoints);
            Assert.Single(page.OutputPoints);
        }
        finally
        {
            await vm.ShutdownAsync();
        }
    }

    [Fact]
    public async Task Poll_AllAddedPointsWhileQuickAddressInvalid_AndClearOnDisconnect()
    {
        var session = new YkIoToolTests.IoSession { Output = 4 };
        var vm = new MainWindowViewModel(session);
        try
        {
            var page = vm.IoPage;
            page.InputByteIndex = "4"; page.InputBitOffset = "7";
            page.AddInputCommand.Execute(null);
            page.OutputByteIndex = "9"; page.OutputBitOffset = "2";
            page.AddOutputCommand.Execute(null);
            page.InputByteIndex = "invalid"; page.OutputByteIndex = "invalid";
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            Invoke(page, "SetPageActive", true);
            await Poll(page);
            Assert.True(page.InputPoints[0].State);
            Assert.True(page.OutputPoints[0].State);
            Assert.Equal(2, session.Calls.Count);
            Assert.False(session.RequestsOverlapped);
            Invoke(page, "SetPageActive", false);
            await Poll(page);
            Assert.Equal(2, session.Calls.Count);
            await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
            Assert.Null(page.InputPoints[0].State);
            Assert.Null(page.OutputPoints[0].State);
            Assert.Single(page.InputPoints);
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
            page.OutputByteIndex = "9"; page.OutputBitOffset = "2";
            page.AddOutputCommand.Execute(null);
            var point = page.OutputPoints[0];
            page.OutputByteIndex = "6"; page.OutputBitOffset = "7";
            await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
            await page.TogglePointOutputCommand.ExecuteAsync(point);
            Assert.True(point.State);
            Assert.Null(page.OutputState);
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
