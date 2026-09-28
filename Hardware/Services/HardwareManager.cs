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

    public Task ConnectAllAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return ExecuteForAllAsync(
            Connections,
            connection => connection.ConnectAsync(cancellationToken),
            "部分硬件连接失败");
    }

    public Task DisconnectAllAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return ExecuteForAllAsync(
            Connections.Reverse(),
            connection => connection.DisconnectAsync(cancellationToken),
            "部分硬件断开失败");
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        var errors = new List<Exception>();
        foreach (var connection in Connections)
        {
            try
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        _connections.Clear();
        _disposed = true;
        GC.SuppressFinalize(this);

        if (errors.Count > 0)
        {
            throw new AggregateException("部分硬件资源释放失败", errors);
        }
    }

    private static async Task ExecuteForAllAsync(
        IEnumerable<IHardwareConnection> connections,
        Func<IHardwareConnection, Task> operation,
        string errorMessage)
    {
        var errors = new List<Exception>();
        foreach (var connection in connections)
        {
            try
            {
                await operation(connection).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(errorMessage, errors);
        }
    }
}