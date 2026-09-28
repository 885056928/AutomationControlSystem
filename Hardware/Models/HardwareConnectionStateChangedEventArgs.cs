namespace Hardware.Models;

public sealed class HardwareConnectionStateChangedEventArgs : EventArgs
{
    public HardwareConnectionStateChangedEventArgs(
        HardwareConnectionState previous,
        HardwareConnectionState current,
        string? message = null)
    {
        Previous = previous;
        Current = current;
        Message = message ?? string.Empty;
    }

    public HardwareConnectionState Previous { get; }

    public HardwareConnectionState Current { get; }

    public string Message { get; }
}