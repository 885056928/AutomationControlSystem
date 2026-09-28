using System.IO.Ports;
using Hardware.Models;

namespace Hardware.Connections;

public sealed class SerialPortConnection : HardwareConnectionBase
{
    private readonly SerialPort _serialPort;
    private bool _disposed;

    public SerialPortConnection(
        string name,
        string portName,
        int baudRate = 9600,
        Parity parity = Parity.None,
        int dataBits = 8,
        StopBits stopBits = StopBits.One)
        : base(name, HardwareConnectionType.SerialPort)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            throw new ArgumentException("Serial port name cannot be empty.", nameof(portName));
        }

        _serialPort = new SerialPort(portName.Trim(), baudRate, parity, dataBits, stopBits)
        {
            ReadTimeout = 1000,
            WriteTimeout = 1000
        };
        _serialPort.DataReceived += OnDataReceived;
    }

    public string PortName => _serialPort.PortName;

    public int BaudRate => _serialPort.BaudRate;

    public override async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsConnected)
        {
            return;
        }

        SetState(HardwareConnectionState.Connecting, $"正在打开串口 {PortName}");
        try
        {
            await Task.Run(() => _serialPort.Open(), cancellationToken).ConfigureAwait(false);
            SetState(HardwareConnectionState.Connected, $"串口 {PortName} 已连接");
        }
        catch (Exception exception)
        {
            SetState(HardwareConnectionState.Fault, exception.Message);
            throw;
        }
    }

    public override Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            if (_serialPort.IsOpen)
            {
                _serialPort.Close();
            }

            SetState(HardwareConnectionState.Disconnected, $"串口 {PortName} 已断开");
        }
        catch (Exception exception)
        {
            SetState(HardwareConnectionState.Fault, exception.Message);
            throw;
        }

        return Task.CompletedTask;
    }

    public override async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!IsConnected)
        {
            throw new InvalidOperationException($"串口 {PortName} 未连接。");
        }

        await _serialPort.BaseStream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        await _serialPort.BaseStream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public override async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _serialPort.DataReceived -= OnDataReceived;

        try
        {
            if (_serialPort.IsOpen)
            {
                _serialPort.Close();
            }
        }
        finally
        {
            _serialPort.Dispose();
            _disposed = true;
            SetState(HardwareConnectionState.Disconnected, $"串口 {PortName} 已释放");
        }
    }

    private void OnDataReceived(object sender, SerialDataReceivedEventArgs eventArgs)
    {
        try
        {
            var available = _serialPort.BytesToRead;
            if (available <= 0)
            {
                return;
            }

            var buffer = new byte[available];
            var read = _serialPort.Read(buffer, 0, buffer.Length);
            if (read > 0)
            {
                RaiseDataReceived(buffer.AsMemory(0, read));
            }
        }
        catch (Exception exception)
        {
            SetState(HardwareConnectionState.Fault, exception.Message);
        }
    }
}