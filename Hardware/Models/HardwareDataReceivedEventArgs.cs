namespace Hardware.Models;

public sealed class HardwareDataReceivedEventArgs : EventArgs
{
    public HardwareDataReceivedEventArgs(ReadOnlyMemory<byte> data)
    {
        Data = data;
    }

    public ReadOnlyMemory<byte> Data { get; }
}