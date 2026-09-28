using System.Net;
using System.Net.Sockets;
using System.Text;
using Hardware.Abstractions;
using Hardware.Connections;
using Hardware.Models;
using Hardware.Services;

namespace Tests;

public sealed class HardwareConnectionTests
{
    [Fact]
    public async Task MotionCardConnection_ConnectsSendsAndDisconnects()
    {
        var driver = new FakeMotionCardDriver();
        await using var connection = new MotionCardConnection("运动控制卡", driver);
        HardwareConnectionState? lastState = null;
        string? received = null;
        connection.StateChanged += (_, eventArgs) => lastState = eventArgs.Current;
        connection.DataReceived += (_, eventArgs) => received = Encoding.UTF8.GetString(eventArgs.Data.Span);

        await connection.ConnectAsync();
        await connection.SendAsync(Encoding.UTF8.GetBytes("MOVE X 100"));
        await connection.DisconnectAsync();

        Assert.True(driver.Opened);
        Assert.True(driver.Closed);
        Assert.Equal("MOVE X 100", driver.LastCommand);
        Assert.Equal("OK", received);
        Assert.Equal(HardwareConnectionState.Disconnected, lastState);
    }

    [Fact]
    public async Task HardwareManager_RegistersConnectsAndDisposesConnections()
    {
        var driver = new FakeMotionCardDriver();
        await using var connection = new MotionCardConnection("运控卡-A", driver);
        await using var manager = new HardwareManager();

        manager.Register(connection);
        await manager.ConnectAsync("运控卡-A");

        Assert.Single(manager.Connections);
        Assert.True(connection.IsConnected);

        await manager.DisconnectAllAsync();

        Assert.False(connection.IsConnected);
    }

    [Fact]
    public async Task TcpConnection_RemoteClose_ChangesStateToDisconnected()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var endPoint = (IPEndPoint)listener.LocalEndpoint;
            var acceptTask = listener.AcceptTcpClientAsync();
            await using var connection = new TcpConnection("测试网口", "127.0.0.1", endPoint.Port);

            await connection.ConnectAsync();
            using var serverClient = await acceptTask;
            serverClient.Close();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (connection.State != HardwareConnectionState.Disconnected &&
                   !timeout.IsCancellationRequested)
            {
                await Task.Delay(20, timeout.Token);
            }

            Assert.Equal(HardwareConnectionState.Disconnected, connection.State);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task HardwareManager_DisposeContinuesAfterOneConnectionFails()
    {
        var manager = new HardwareManager();
        var failing = new FakeHardwareConnection("失败连接", throwOnDispose: true);
        var healthy = new FakeHardwareConnection("正常连接");
        manager.Register(failing);
        manager.Register(healthy);

        var exception = await Assert.ThrowsAsync<AggregateException>(async () => await manager.DisposeAsync());

        Assert.Contains(exception.InnerExceptions, item => item.Message == "dispose failed");
        Assert.True(healthy.Disposed);
    }
    private sealed class FakeHardwareConnection : IHardwareConnection
    {
        private readonly bool _throwOnDispose;
        private HardwareConnectionState _state = HardwareConnectionState.Disconnected;

        public FakeHardwareConnection(string name, bool throwOnDispose = false)
        {
            Name = name;
            _throwOnDispose = throwOnDispose;
        }

        public string Name { get; }

        public HardwareConnectionType ConnectionType => HardwareConnectionType.Custom;

        public HardwareConnectionState State => _state;

        public bool IsConnected => _state == HardwareConnectionState.Connected;

        public bool Disposed { get; private set; }

        public event EventHandler<HardwareConnectionStateChangedEventArgs>? StateChanged
        {
            add { }
            remove { }
        }

        public event EventHandler<HardwareDataReceivedEventArgs>? DataReceived
        {
            add { }
            remove { }
        }

        public Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            _state = HardwareConnectionState.Connected;
            return Task.CompletedTask;
        }

        public Task DisconnectAsync(CancellationToken cancellationToken = default)
        {
            _state = HardwareConnectionState.Disconnected;
            return Task.CompletedTask;
        }

        public Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            if (_throwOnDispose)
            {
                throw new InvalidOperationException("dispose failed");
            }

            return ValueTask.CompletedTask;
        }
    }
    private sealed class FakeMotionCardDriver : IMotionCardDriver
    {
        public string DriverName => "FakeMotionCard";

        public bool Opened { get; private set; }

        public bool Closed { get; private set; }

        public string? LastCommand { get; private set; }

        public Task OpenAsync(CancellationToken cancellationToken = default)
        {
            Opened = true;
            return Task.CompletedTask;
        }

        public Task CloseAsync(CancellationToken cancellationToken = default)
        {
            Closed = true;
            return Task.CompletedTask;
        }

        public Task ExecuteAsync(string command, CancellationToken cancellationToken = default)
        {
            LastCommand = command;
            return Task.CompletedTask;
        }

        public Task<string?> ReadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<string?>("OK");
        }
    }
}