using System.Net.Sockets;
using Hardware.Models;

namespace Hardware.Connections;

public sealed class TcpConnection : HardwareConnectionBase
{
    private readonly string _host;
    private readonly int _port;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private CancellationTokenSource? _readCancellation;
    private Task? _readTask;
    private bool _closing;
    private bool _disposed;

    public TcpConnection(string name, string host, int port)
        : base(name, HardwareConnectionType.TcpNetwork)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new ArgumentException("Host cannot be empty.", nameof(host));
        }

        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
        }

        _host = host.Trim();
        _port = port;
    }

    public string Host => _host;

    public int Port => _port;

    public override async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsConnected)
        {
            return;
        }

        SetState(HardwareConnectionState.Connecting, $"正在连接 {_host}:{_port}");
        try
        {
            _readCancellation?.Dispose();
            _readCancellation = null;
            _readTask = null;
            CloseClient();

            var client = new TcpClient();
            await client.ConnectAsync(_host, _port, cancellationToken).ConfigureAwait(false);
            _client = client;
            _stream = client.GetStream();
            _closing = false;
            _readCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _readTask = ReadLoopAsync(_stream, _readCancellation.Token);
            SetState(HardwareConnectionState.Connected, $"{_host}:{_port} 已连接");
        }
        catch (Exception exception)
        {
            CloseClient();
            SetState(HardwareConnectionState.Fault, exception.Message);
            throw;
        }
    }

    public override async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        _closing = true;
        _readCancellation?.Cancel();
        CloseClient();

        if (_readTask is not null)
        {
            try
            {
                await _readTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        _readTask = null;
        _readCancellation?.Dispose();
        _readCancellation = null;
        SetState(HardwareConnectionState.Disconnected, $"{_host}:{_port} 已断开");
    }

    public override async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_stream is null || !IsConnected)
        {
            throw new InvalidOperationException($"{_host}:{_port} 未连接。");
        }

        await _stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public override async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        if (State != HardwareConnectionState.Disconnected)
        {
            await DisconnectAsync().ConfigureAwait(false);
        }

        _disposed = true;
        CloseClient();
        GC.SuppressFinalize(this);
    }

    private async Task ReadLoopAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    if (!_closing)
                    {
                        SetState(HardwareConnectionState.Disconnected, $"{_host}:{_port} 已由远端断开");
                    }

                    break;
                }

                RaiseDataReceived(buffer.AsMemory(0, read));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (!_closing)
        {
            SetState(HardwareConnectionState.Fault, exception.Message);
        }
    }

    private void CloseClient()
    {
        _stream?.Dispose();
        _stream = null;
        _client?.Dispose();
        _client = null;
    }
}