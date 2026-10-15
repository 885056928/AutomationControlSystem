namespace RunTimeData.Models;

public sealed record DigitalIoSnapshot
{
    public bool IsSupported { get; init; }
    public IReadOnlyList<DigitalIoRuntimeState> Points { get; init; } = [];
}
