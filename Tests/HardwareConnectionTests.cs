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