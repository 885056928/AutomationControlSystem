using Serilog.Events;

namespace Common.Logging;

public interface ILogService : IDisposable
{
    string LogRootDirectory { get; }

    LogStorageOptions Options { get; }

    void ApplyOptions(LogStorageOptions options);

    string CurrentUser { get; }

    void SetCurrentUser(string userName);

    void Write(
        LogCategory category,
        LogEventLevel level,
        string message,
        string? source = null,
        object? details = null,
        Exception? exception = null);

    void Operation(string message, string? source = null, object? details = null);

    void Alarm(string message, string? source = null, object? details = null, Exception? exception = null);

    void Debug(string message, string? source = null, object? details = null);

    void Communication(string message, string? source = null, object? details = null);

    void Process(string message, string? source = null, object? details = null);

    IReadOnlyList<LogEntry> Query(DateTime date, LogCategory category, int maxEntries = 500);
}