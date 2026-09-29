using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Common.Services;
using Hardware.Abstractions;
using Hardware.Connections;
using Hardware.Models;
using Motion.Models;
using Motion.Services;

namespace Tests;

public sealed class StateAndResourceTests
{
    [Theory]
    [InlineData("language")]
    [InlineData("theme")]
    [InlineData("version")]
    [InlineData("device")]
    [InlineData("logs")]
    public void FailedConfigurationSave_DoesNotPublishOrLeakChanges(string setting)
    {
        var root = Path.Combine(Path.GetTempPath(), $"config-state-{Guid.NewGuid():N}");
        try
        {
            var path = Path.Combine(root, "SystemConfig.json");
            var service = new AppConfigService(path);
            var original = JsonSerializer.Serialize(service.Current);
            var originalFile = File.ReadAllText(path);
            // 禁止替换目标文件，确定性模拟保存失败，不修改实际配置目录。
            using (var lockedFile = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var error = Record.Exception(() =>
                {
                    switch (setting)
                    {
                        case "language": service.SetLanguage("en-US"); break;
                        case "theme": service.SetTheme(true); break;
                        case "version": service.SetVersion("9.9.9"); break;
                        case "device": service.SetDeviceCode("CHANGED"); break;
                        case "logs": service.SetLogSettings("changed-logs", 2, 3); break;
                    }
                });
                Assert.True(error is IOException or UnauthorizedAccessException);
                Assert.Equal(original, JsonSerializer.Serialize(service.Current));
                Assert.Equal(originalFile, File.ReadAllText(path));
            }
            service.Save();
            Assert.Equal(original, JsonSerializer.Serialize(new AppConfigService(path).Current));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Theory]
    [InlineData("enable")]
    [InlineData("home")]
    [InlineData("absolute")]
    [InlineData("relative")]
    [InlineData("stop")]
    public async Task CancelledAxisCommand_DoesNotChangeState(string command)
    {
        await using var controller = new SimulationMotionController();
        await controller.ConnectAsync();
        await controller.EnableAxisAsync("X", true);
        await controller.MoveAbsoluteAsync("X", 12, 3);
        var before = (await controller.ReadSnapshotAsync()).Axes.Single(axis => axis.AxisId == "X");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ExecuteAxisCommand(controller, command, new CancellationToken(true)));
        Assert.Equal(before, (await controller.ReadSnapshotAsync()).Axes.Single(axis => axis.AxisId == "X"));
    }

    [Theory]
    [InlineData("enable")]
    [InlineData("home")]
    [InlineData("absolute")]
    [InlineData("relative")]
    public async Task EmergencyStop_RejectsMotionButAllowsStopAndDisable(string command)
    {
        await using var controller = new SimulationMotionController();
        await controller.ConnectAsync();
        await controller.MoveAbsoluteAsync("X", 12, 3);
        await controller.EmergencyStopAsync();
        var before = (await controller.ReadSnapshotAsync()).Axes.Single(axis => axis.AxisId == "X");
        var result = await ExecuteAxisCommand(controller, command);
        Assert.False(result.Success);
        Assert.Equal(before, (await controller.ReadSnapshotAsync()).Axes.Single(axis => axis.AxisId == "X"));
        Assert.True((await controller.StopAsync("X")).Success);
        Assert.True((await controller.EnableAxisAsync("X", false)).Success);
        Assert.True((await controller.ReadSnapshotAsync()).EmergencyStopActive);
    }

    [Fact]
    public async Task ConnectAlreadyConnected_DoesNotClearEmergencyStop()
    {
        await using var controller = new SimulationMotionController();
        await controller.ConnectAsync();
        await controller.EmergencyStopAsync();
        await controller.ConnectAsync();
        Assert.True((await controller.ReadSnapshotAsync()).EmergencyStopActive);
    }

    [Fact]
    public async Task Tcp_ConnectTokenDoesNotCancelEstablishedReceiveLoop()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        await using var connection = new TcpConnection("test", "127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
        using var connectCancellation = new CancellationTokenSource();
        var received = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.DataReceived += (_, args) => received.TrySetResult(args.Data.Span[0]);
        await connection.ConnectAsync(connectCancellation.Token);
        using var server = await listener.AcceptTcpClientAsync();
        connectCancellation.Cancel();
        await server.GetStream().WriteAsync(new byte[] { 42 });
        Assert.Equal(42, await received.Task.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.True(connection.IsConnected);
    }

    [Fact]
    public async Task Tcp_ReceivedMemoryRemainsStableAfterNextReceive()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        await using var connection = new TcpConnection("test", "127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
        var first = new TaskCompletionSource<ReadOnlyMemory<byte>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.DataReceived += (_, args) =>
        {
            if (!first.TrySetResult(args.Data)) second.TrySetResult();
        };
        await connection.ConnectAsync();
        using var server = await listener.AcceptTcpClientAsync();
        await server.GetStream().WriteAsync(new byte[] { 1 });
        var retained = await first.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await server.GetStream().WriteAsync(new byte[] { 2 });
        await second.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(1, retained.Span[0]);
    }

    [Fact]
    public async Task Tcp_RemoteEndOfStream_ReleasesSocketAndAllowsReconnect()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        await using var connection = new TcpConnection("test", "127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.StateChanged += (_, args) =>
        {
            if (args.Current == HardwareConnectionState.Disconnected) disconnected.TrySetResult();
        };
        await connection.ConnectAsync();
        using var server = await listener.AcceptTcpClientAsync();
        var serverStream = server.GetStream();
        server.Client.Shutdown(SocketShutdown.Send);
        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(3));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        Assert.Equal(0, await serverStream.ReadAsync(new byte[1], timeout.Token));
        await connection.ConnectAsync();
        using var reconnected = await listener.AcceptTcpClientAsync(timeout.Token);
        Assert.True(connection.IsConnected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MotionCard_CloseFailure_StillDisposesDriverAndReportsErrors(bool failDispose)
    {
        var driver = new FailingDriver(failDispose);
        var connection = new MotionCardConnection("card", driver);
        await connection.ConnectAsync();
        var error = await Record.ExceptionAsync(async () => await connection.DisposeAsync());
        Assert.NotNull(error);
        Assert.Contains("close failed", error.ToString());
        if (failDispose) Assert.Contains("dispose failed", error.ToString());
        Assert.Equal(1, driver.DisposeCount);
        await connection.DisposeAsync();
        Assert.Equal(1, driver.DisposeCount);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => connection.ConnectAsync());
    }

    [Fact]
    public async Task Tcp_CancelledConnect_CleansUpAndCanReconnect()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        await using var connection = new TcpConnection("test", "127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
        using var cancellation = new CancellationTokenSource();
        connection.StateChanged += (_, args) =>
        {
            if (args.Current == HardwareConnectionState.Connecting) cancellation.Cancel();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connection.ConnectAsync(cancellation.Token));
        Assert.Equal(HardwareConnectionState.Disconnected, connection.State);
        await connection.ConnectAsync();
        using var server = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(connection.IsConnected);
        await connection.DisconnectAsync();
        Assert.Equal(HardwareConnectionState.Disconnected, connection.State);
    }

    [Fact]
    public async Task Tcp_OverlappingConnectCalls_OpenOnlyOneSession()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connection = new TcpConnection("test", "127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
        try
        {
            await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => connection.ConnectAsync()))
                .WaitAsync(TimeSpan.FromSeconds(3));
            using var server = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(listener.Pending());
            await connection.DisposeAsync();
            await connection.DisposeAsync();
            Assert.False(connection.IsConnected);
            await Assert.ThrowsAsync<ObjectDisposedException>(() => connection.ConnectAsync());
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }

    [Fact]
    public async Task MotionCard_CloseFailure_StillDisposesSynchronousDriver()
    {
        var driver = new SynchronousDriver();
        var connection = new MotionCardConnection("card", driver);
        await connection.ConnectAsync();
        await Assert.ThrowsAsync<IOException>(async () => await connection.DisposeAsync());
        Assert.True(driver.Disposed);
        await connection.DisposeAsync();
    }

    private static Task<MotionOperationResult> ExecuteAxisCommand(SimulationMotionController controller, string command, CancellationToken token = default)
    {
        return command switch
        {
            "enable" => controller.EnableAxisAsync("X", true, token),
            "home" => controller.HomeAsync("X", token),
            "absolute" => controller.MoveAbsoluteAsync("X", 30, 4, token),
            "relative" => controller.MoveRelativeAsync("X", 2, 4, token),
            "stop" => controller.StopAsync("X", token),
            _ => throw new ArgumentOutOfRangeException(nameof(command))
        };
    }

    private sealed class FailingDriver(bool failDispose) : IMotionCardDriver, IAsyncDisposable
    {
        public string DriverName => "test";
        public int DisposeCount { get; private set; }
        public Task OpenAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CloseAsync(CancellationToken cancellationToken = default) => throw new IOException("close failed");
        public Task ExecuteAsync(string command, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<string?> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            if (failDispose) throw new IOException("dispose failed");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class SynchronousDriver : IMotionCardDriver, IDisposable
    {
        public string DriverName => "sync-test";
        public bool Disposed { get; private set; }
        public Task OpenAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CloseAsync(CancellationToken cancellationToken = default) => throw new IOException("close failed");
        public Task ExecuteAsync(string command, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<string?> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public void Dispose() => Disposed = true;
    }
}
