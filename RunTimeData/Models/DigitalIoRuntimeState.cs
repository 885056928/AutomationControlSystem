namespace RunTimeData.Models;

public sealed record DigitalIoRuntimeState
{
    public string PointId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public DigitalIoDirection Direction { get; init; }
    public bool Value { get; init; }
}
