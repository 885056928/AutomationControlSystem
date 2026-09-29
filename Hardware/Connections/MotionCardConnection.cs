using System.Text;
using Hardware.Abstractions;
using Hardware.Models;

namespace Hardware.Connections;

public sealed class MotionCardConnection : HardwareConnectionBase
{
    private readonly IMotionCardDriver _driver;
    private bool _disposed;

    public MotionCardConnection(string name, IMotionCardDriver driver)
        : base(name, HardwareConnectionType.MotionCard)
    {
        _driver = driver ?? throw new ArgumentNullException(nameof(driver));
    }

    public string DriverName => _driver.DriverName;

    public override async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsConnected)
        {
            return;
        }

        SetState(HardwareConnectionState.Connecting, $"正在加载运动控制卡驱动：{DriverName}");
        try
        {
            await _driver.OpenAsync(cancellationToken).ConfigureAwait(false);
            SetState(HardwareConnectionState.Connected, $"运动控制卡已连接：{DriverName}");
        }
        catch (Exception exception)
        {
            SetState(HardwareConnectionState.Fault, exception.Message);
            throw;
        }
    }

    public override async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            await _driver.CloseAsync(cancellationToken).ConfigureAwait(false);
            SetState(HardwareConnectionState.Disconnected, $"运动控制卡已断开：{DriverName}");
        }
        catch (Exception exception)
        {
            SetState(HardwareConnectionState.Fault, exception.Message);
            throw;
        }
    }

    public override async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!IsConnected)
        {
            throw new InvalidOperationException($"运动控制卡未连接：{DriverName}");
        }

        var command = Encoding.UTF8.GetString(data.Span);
        await _driver.ExecuteAsync(command, cancellationToken).ConfigureAwait(false);

        var response = await _driver.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(response))
        {
            RaiseDataReceived(Encoding.UTF8.GetBytes(response));
        }
    }

    public override async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        var errors = new List<Exception>();
        try
        {
            if (State != HardwareConnectionState.Disconnected)
            {
                await DisconnectAsync().ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        // 关闭设备失败也必须尝试释放驱动句柄，并保留两个阶段的错误。
        try
        {
            if (_driver is IAsyncDisposable asyncDisposable)
            {
                await asyncDisposable.DisposeAsync().ConfigureAwait(false);
            }
            else if (_driver is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }
        finally
        {
            _disposed = true;
            GC.SuppressFinalize(this);
        }

        if (errors.Count == 1)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();
        }
        if (errors.Count > 1)
        {
            throw new AggregateException("运动控制卡关闭及资源释放失败", errors);
        }
    }
}
