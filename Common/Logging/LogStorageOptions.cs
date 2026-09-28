using System.IO;
using Common.Configuration;

namespace Common.Logging;

public sealed class LogStorageOptions
{
    public const int DefaultRetentionDays = 30;
    public const int DefaultMaxSizeMb = 1024;

    public LogStorageOptions(string logDirectory, int retentionDays, int maxSizeMb)
    {
        if (string.IsNullOrWhiteSpace(logDirectory))
        {
            throw new ArgumentException("Log directory cannot be empty.", nameof(logDirectory));
        }

        LogDirectory = logDirectory.Trim();
        RetentionDays = Math.Max(1, retentionDays);
        MaxSizeMb = Math.Max(1, maxSizeMb);
    }

    public string LogDirectory { get; }

    public int RetentionDays { get; }

    public int MaxSizeMb { get; }

    public long MaxTotalBytes => MaxSizeMb * 1024L * 1024L;

    public string ResolveLogDirectory(string? baseDirectory = null)
    {
        var effectiveBaseDirectory = baseDirectory ?? AppContext.BaseDirectory;
        return Path.GetFullPath(Path.IsPathRooted(LogDirectory)
            ? LogDirectory
            : Path.Combine(effectiveBaseDirectory, LogDirectory));
    }

    public static LogStorageOptions CreateDefault(string? baseDirectory = null)
    {
        return new LogStorageOptions(
            baseDirectory is null
                ? AppPaths.DefaultLogDirectory
                : Path.Combine(baseDirectory, "Logs"),
            DefaultRetentionDays,
            DefaultMaxSizeMb);
    }
}