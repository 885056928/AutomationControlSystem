using System.Collections.Concurrent;
using Hardware.Abstractions;

namespace Hardware.Services;

public sealed class HardwareManager : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, IHardwareConnection> _connections =
        new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public IReadOnlyList<IHardwareConnection> Connections =>
        _connections.Values.OrderBy(connection => connection.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public void Register(IHardwareConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_connections.TryAdd(connection.Name, connection))
        {
            throw new InvalidOperationException($"硬件连接已存在：{connection.Name}");
        }
    }

    public bool Remove(string name)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _connections.TryRemove(name, out _);
    }

    public IHardwareConnection? Get(string name)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _connections.TryGetValue(name, out var connection) ? connection : null;
    }

    public async Task ConnectAsync(string name, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = Get(name) ?? throw new KeyNotFoundException($"未找到硬件连接：{name}");
        await connection.ConnectAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DisconnectAsync(string name, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = Get(name) ?? throw new KeyNotFoundException($"未找到硬件连接：{name}");
        await connection.DisconnectAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ConnectAllAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (var connection in Connections)
        {
            await connection.ConnectAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task DisconnectAllAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (var connection in Connections.Reverse())
        {
            await connection.DisconnectAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        foreach (var connection in Connections)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }

        _connections.Clear();
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}