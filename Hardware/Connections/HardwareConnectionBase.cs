using Hardware.Abstractions;
using Hardware.Models;

namespace Hardware.Connections;

public abstract class HardwareConnectionBase : IHardwareConnection
{
    private readonly object _syncRoot = new();
    private HardwareConnectionState _state = HardwareConnectionState.Disconnected;

    protected HardwareConnectionBase(string name, HardwareConnectionType connectionType)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Connection name cannot be empty.", nameof(name));
        }

        Name = name.Trim();
        ConnectionType = connectionType;
    }

    public string Name { get; }

    public HardwareConnectionType ConnectionType { get; }

    public HardwareConnectionState State
    {
        get
        {
            lock (_syncRoot)
            {
                return _state;
            }
        }
    }

    public bool IsConnected => State == HardwareConnectionState.Connected;

    public event EventHandler<HardwareConnectionStateChangedEventArgs>? StateChanged;

    public event EventHandler<HardwareDataReceivedEventArgs>? DataReceived;

    public abstract Task ConnectAsync(CancellationToken cancellationToken = default);

    public abstract Task DisconnectAsync(CancellationToken cancellationToken = default);

    public abstract Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);

    public virtual async ValueTask DisposeAsync()
    {
        if (State != HardwareConnectionState.Disconnected)
        {
            await DisconnectAsync().ConfigureAwait(false);
        }

        GC.SuppressFinalize(this);
    }

    protected void SetState(HardwareConnectionState state, string? message = null)
    {
        HardwareConnectionState previous;
        lock (_syncRoot)
        {
            if (_state == state)
            {
                return;
            }

            previous = _state;
            _state = state;
        }

        StateChanged?.Invoke(this, new HardwareConnectionStateChangedEventArgs(previous, state, message));
    }

    protected void RaiseDataReceived(ReadOnlyMemory<byte> data)
    {
        DataReceived?.Invoke(this, new HardwareDataReceivedEventArgs(data));
    }
}