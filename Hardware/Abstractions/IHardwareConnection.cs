using Hardware.Models;

namespace Hardware.Abstractions;

public interface IHardwareConnection : IAsyncDisposable
{
    string Name { get; }

    HardwareConnectionType ConnectionType { get; }

    HardwareConnectionState State { get; }

    bool IsConnected { get; }

    event EventHandler<HardwareConnectionStateChangedEventArgs>? StateChanged;

    event EventHandler<HardwareDataReceivedEventArgs>? DataReceived;

    Task ConnectAsync(CancellationToken cancellationToken = default);

    Task DisconnectAsync(CancellationToken cancellationToken = default);

    Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
}