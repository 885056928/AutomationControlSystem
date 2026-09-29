using System.Net.Sockets;
using Hardware.Models;

namespace Hardware.Connections;

public sealed class TcpConnection : HardwareConnectionBase
{
    private readonly string _host;
    private readonly int _port;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private TcpClient? _client;
    private NetworkStream? _stream;
    private CancellationTokenSource? _readCancellation;
    private Task? _readTask;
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
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (IsConnected)
            {
                return;
            }

            // 上一轮接收结束后才能复用字段，避免旧连接覆盖新连接状态。
            await StopReadLoopAsync().ConfigureAwait(false);
            SetState(HardwareConnectionState.Connecting, $"正在连接 {_host}:{_port}");
            try
            {
                _client = new TcpClient();
                await _client.ConnectAsync(_host, _port, cancellationToken).ConfigureAwait(false);
                _stream = _client.GetStream();
                // 调用方令牌只约束本次连接；成功后的接收生命周期由断开/释放负责。
                _readCancellation = new CancellationTokenSource();
                // 先发布连接状态，避免同步读到远端关闭后又被覆盖为已连接。
                SetState(HardwareConnectionState.Connected, $"{_host}:{_port} 已连接");
                _readTask = ReadLoopAsync(_client, _stream, _readCancellation.Token);
            }
            catch (Exception exception)
            {
                await StopReadLoopAsync().ConfigureAwait(false);
                SetState(exception is OperationCanceledException
                    ? HardwareConnectionState.Disconnected : HardwareConnectionState.Fault, exception.Message);
                throw;
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public override async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await StopReadLoopAsync().ConfigureAwait(false);
            SetState(HardwareConnectionState.Disconnected, $"{_host}:{_port} 已断开");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public override async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var stream = _stream;
        if (stream is null || !IsConnected)
        {
            throw new InvalidOperationException($"{_host}:{_port} 未连接。");
        }

        await stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public override async ValueTask DisposeAsync()
    {
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            // 远端断开也可能留下已完成的接收任务和取消源，不能只检查连接状态。
            await StopReadLoopAsync().ConfigureAwait(false);
            SetState(HardwareConnectionState.Disconnected, $"{_host}:{_port} 已断开");
            GC.SuppressFinalize(this);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task StopReadLoopAsync()
    {
        try
        {
            _readCancellation?.Cancel();
            CloseClient();
            if (_readTask is not null)
            {
                await _readTask.ConfigureAwait(false);
            }
        }
        finally
        {
            _readTask = null;
            _readCancellation?.Dispose();
            _readCancellation = null;
        }
    }

    private async Task ReadLoopAsync(TcpClient client, NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        var endState = HardwareConnectionState.Disconnected;
        var endMessage = $"{_host}:{_port} 已由远端断开";
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                // 订阅者可能异步保留数据，不能把下一轮会覆盖的接收缓冲区交出去。
                RaiseDataReceived(buffer.AsMemory(0, read).ToArray());
            }
        }
        catch (Exception exception) when (cancellationToken.IsCancellationRequested
            && exception is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // 主动断开导致的读取消属于正常结束，最终状态由断开流程发布。
        }
        catch (Exception exception)
        {
            endState = HardwareConnectionState.Fault;
            endMessage = exception.Message;
        }
        finally
        {
            // 远端 EOF 或接收故障都结束本连接，只释放本轮持有的客户端。
            client.Dispose();
            if (!cancellationToken.IsCancellationRequested)
            {
                SetState(endState, endMessage);
            }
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