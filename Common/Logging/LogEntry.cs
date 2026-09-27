namespace Common.Logging;

public sealed record LogEntry(
    DateTimeOffset Timestamp,
    LogCategory Category,
    string User,
    string Message);