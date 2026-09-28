using Serilog.Events;

namespace Common.Logging;

public sealed class NullLogService : ILogService
{
    public string LogRootDirectory => string.Empty;

    public LogStorageOptions Options { get; } = LogStorageOptions.CreateDefault();

    public string CurrentUser { get; private set; } = "SYSTEM";

    public void SetCurrentUser(string userName)
    {
        CurrentUser = string.IsNullOrWhiteSpace(userName) ? "SYSTEM" : userName.Trim();
    }

    public void ApplyOptions(LogStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
    }

    public void Write(
        LogCategory category,
        LogEventLevel level,
        string message,
        string? source = null,
        object? details = null,
        Exception? exception = null)
    {
    }

    public void Operation(string message, string? source = null, object? details = null)
    {
    }

    public void Alarm(string message, string? source = null, object? details = null, Exception? exception = null)
    {
    }

    public void Debug(string message, string? source = null, object? details = null)
    {
    }

    public void Communication(string message, string? source = null, object? details = null)
    {
    }

    public void Process(string message, string? source = null, object? details = null)
    {
    }

    public IReadOnlyList<LogEntry> Query(DateTime date, LogCategory category, int maxEntries = 500)
    {
        return [];
    }

    public void Dispose()
    {
    }
}