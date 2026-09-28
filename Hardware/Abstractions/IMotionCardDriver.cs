namespace Hardware.Abstractions;

public interface IMotionCardDriver
{
    string DriverName { get; }

    Task OpenAsync(CancellationToken cancellationToken = default);

    Task CloseAsync(CancellationToken cancellationToken = default);

    Task ExecuteAsync(string command, CancellationToken cancellationToken = default);

    Task<string?> ReadAsync(CancellationToken cancellationToken = default);
}