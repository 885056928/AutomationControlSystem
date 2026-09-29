using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Serilog;
using Serilog.Events;
using Serilog.Filters;

namespace Common.Logging;

public sealed class SerilogLogService : ILogService
{
    private const string OutputTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} | {CurrentUser} | {Message:lj}{NewLine}{Exception}";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    private static readonly TimeSpan RotationRetryDelay = TimeSpan.FromMinutes(1);

    private readonly object _syncRoot = new();
    private readonly string _baseDirectory;
    private readonly Func<DateTime> _dateTimeProvider;
    private readonly Timer _rotationTimer;
    private LogStorageOptions _options;
    private Serilog.ILogger? _logger;
    private DateTime _currentDate;
    private string _currentUser = "SYSTEM";
    private bool _disposed;

    public SerilogLogService(string? baseDirectory = null, Func<DateTime>? dateTimeProvider = null)
        : this(LogStorageOptions.CreateDefault(baseDirectory), baseDirectory, dateTimeProvider)
    {
    }

    public SerilogLogService(
        LogStorageOptions options,
        string? baseDirectory = null,
        Func<DateTime>? dateTimeProvider = null)
    {
        _baseDirectory = Path.GetFullPath(baseDirectory ?? AppContext.BaseDirectory);
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _dateTimeProvider = dateTimeProvider ?? (() => DateTime.Now);

        lock (_syncRoot)
        {
            RotateIfNeededCore();
            _rotationTimer = new Timer(OnRotationTimer, null, GetDelayUntilNextDay(), Timeout.InfiniteTimeSpan);
        }
    }

    public string LogRootDirectory
    {
        get
        {
            lock (_syncRoot)
            {
                return _options.ResolveLogDirectory(_baseDirectory);
            }
        }
    }

    public LogStorageOptions Options
    {
        get
        {
            lock (_syncRoot)
            {
                return _options;
            }
        }
    }

    public void ApplyOptions(LogStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        lock (_syncRoot)
        {
            ThrowIfDisposed();

            var previousOptions = _options;
            var previousLogger = _logger;
            var previousDate = _currentDate;
            try
            {
                var session = CreateLoggerSession(options);
                _options = options;
                _logger = session.Logger;
                _currentDate = session.Date;
                (previousLogger as IDisposable)?.Dispose();
            }
            catch
            {
                _options = previousOptions;
                _logger = previousLogger;
                _currentDate = previousDate;
                throw;
            }
        }
    }

    public string CurrentUser
    {
        get
        {
            lock (_syncRoot)
            {
                return _currentUser;
            }
        }
    }

    public void SetCurrentUser(string userName)
    {
        lock (_syncRoot)
        {
            ThrowIfDisposed();
            _currentUser = NormalizeUser(userName);
        }
    }

    public void Write(
        LogCategory category,
        LogEventLevel level,
        string message,
        string? source = null,
        object? details = null,
        Exception? exception = null)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            message = "(empty message)";
        }

        lock (_syncRoot)
        {
            ThrowIfDisposed();
            TryRotateForExistingLogger();

            var content = BuildContent(message, source, details);
            _logger!
                .ForContext("LogCategory", category.ToString())
                .ForContext("CurrentUser", _currentUser)
                .ForContext("LogSource", string.IsNullOrWhiteSpace(source) ? "Application" : source.Trim())
                .Write(level, exception, "{LogContent}", content);
        }
    }

    public void Operation(string message, string? source = null, object? details = null)
    {
        Write(LogCategory.Operation, LogEventLevel.Information, message, source, details);
    }

    public void Alarm(string message, string? source = null, object? details = null, Exception? exception = null)
    {
        Write(LogCategory.Alarm, LogEventLevel.Warning, message, source, details, exception);
    }

    public void Debug(string message, string? source = null, object? details = null)
    {
        Write(LogCategory.Debug, LogEventLevel.Debug, message, source, details);
    }

    public void Communication(string message, string? source = null, object? details = null)
    {
        Write(LogCategory.Communication, LogEventLevel.Information, message, source, details);
    }

    public void Process(string message, string? source = null, object? details = null)
    {
        Write(LogCategory.Process, LogEventLevel.Information, message, source, details);
    }

    public IReadOnlyList<LogEntry> Query(DateTime date, LogCategory category, int maxEntries = 500)
    {
        if (maxEntries <= 0)
        {
            return [];
        }

        var filePath = GetLogFilePath(
            Path.Combine(LogRootDirectory, date.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
            category);
        if (!File.Exists(filePath))
        {
            return [];
        }

        var entries = new List<LogEntry>();
        foreach (var line in ReadLastLines(filePath, maxEntries))
        {
            if (TryParseLine(line, category, out var entry))
            {
                entries.Add(entry);
            }
        }

        entries.Reverse();
        return entries;
    }

    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _rotationTimer.Dispose();
            (_logger as IDisposable)?.Dispose();
            _logger = null;
        }
    }
    private void OnRotationTimer(object? state)
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }

            var rotated = TryRotateForExistingLogger();
            // I/O 故障使用有界退避重试，避免未处理的定时器异常终止进程。
            _rotationTimer.Change(rotated ? GetDelayUntilNextDay() : RotationRetryDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private bool TryRotateForExistingLogger()
    {
        try
        {
            RotateIfNeededCore();
            return true;
        }
        catch (Exception exception) when (_logger is not null
            && (exception is IOException || exception is UnauthorizedAccessException))
        {
            // 新日志目录不可用时继续使用原日志；诊断不再调用 Write，防止递归轮转。
            System.Diagnostics.Trace.TraceError($"日志轮转失败，保留原日志并等待重试：{exception}");
            return false;
        }
    }

    private void RotateIfNeededCore()
    {
        var currentDate = _dateTimeProvider().Date;
        if (_logger is not null && _currentDate == currentDate)
        {
            return;
        }

        var previousLogger = _logger;
        var session = CreateLoggerSession(_options, currentDate);
        _logger = session.Logger;
        _currentDate = session.Date;
        (previousLogger as IDisposable)?.Dispose();
    }

    private (Serilog.ILogger Logger, DateTime Date) CreateLoggerSession(
        LogStorageOptions options,
        DateTime? date = null)
    {
        var currentDate = date?.Date ?? _dateTimeProvider().Date;
        var rootDirectory = options.ResolveLogDirectory(_baseDirectory);
        CleanupStorageCore(rootDirectory, options, currentDate);

        var directory = Path.Combine(rootDirectory, currentDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        EnsureLogFilesExist(directory);

        return (CreateLogger(directory), currentDate);
    }

    private static void CleanupStorageCore(
        string rootDirectory,
        LogStorageOptions options,
        DateTime currentDate)
    {
        if (!Directory.Exists(rootDirectory))
        {
            return;
        }

        DeleteExpiredFolders(rootDirectory, options.RetentionDays, currentDate);
        EnforceCapacity(rootDirectory, options.MaxTotalBytes);
    }

    private static void DeleteExpiredFolders(
        string rootDirectory,
        int retentionDays,
        DateTime currentDate)
    {
        var cutoffDate = currentDate.Date.AddDays(-retentionDays);
        foreach (var directory in Directory.EnumerateDirectories(rootDirectory))
        {
            var folderName = Path.GetFileName(directory);
            if (!DateTime.TryParseExact(
                    folderName,
                    "yyyyMMdd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var folderDate))
            {
                continue;
            }

            if (folderDate.Date >= cutoffDate)
            {
                continue;
            }

            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }
            foreach (var file in EnumerateOwnedLogFiles(directory))
            {
                TryDeleteLogFile(file);
            }
            // 只删除已清空的日期目录，用户文件及子目录必须保留。
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                TryDeleteDirectory(directory);
            }
        }
    }

    private static void EnforceCapacity(string rootDirectory, long maxTotalBytes)
    {
        var files = Directory
            .EnumerateDirectories(rootDirectory)
            .Where(directory => DateTime.TryParseExact(Path.GetFileName(directory), "yyyyMMdd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0)
            .SelectMany(EnumerateOwnedLogFiles)
            .Where(file => file.Exists)
            .OrderBy(file => file.LastWriteTimeUtc)
            .ThenBy(file => file.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var totalBytes = files.Sum(file => file.Length);
        if (totalBytes <= maxTotalBytes)
        {
            return;
        }

        foreach (var file in files)
        {
            if (totalBytes <= maxTotalBytes)
            {
                break;
            }

            var fileSize = file.Length;
            if (TryDeleteLogFile(file))
            {
                totalBytes -= fileSize;
            }
        }
    }

    private static IEnumerable<FileInfo> EnumerateOwnedLogFiles(string directory)
    {
        // 清理范围仅限日期目录中的五类日志，不递归进入子目录或链接目标。
        return Enum.GetValues<LogCategory>()
            .Select(category => new FileInfo(GetLogFilePath(directory, category)))
            .Where(file => file.Exists && (file.Attributes & FileAttributes.ReparsePoint) == 0);
    }

    private static bool TryDeleteLogFile(FileInfo file)
    {
        try
        {
            file.Delete();
            return true;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceError($"日志文件清理失败：{file.FullName}；{exception}");
            return false;
        }
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: false);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceError($"空日志目录清理失败：{directory}；{exception}");
        }
    }
    private static Serilog.ILogger CreateLogger(string directory)
    {
        var configuration = new LoggerConfiguration()
            .MinimumLevel.Verbose();

        AddCategorySink(configuration, directory, LogCategory.Operation);
        AddCategorySink(configuration, directory, LogCategory.Alarm);
        AddCategorySink(configuration, directory, LogCategory.Debug);
        AddCategorySink(configuration, directory, LogCategory.Communication);
        AddCategorySink(configuration, directory, LogCategory.Process);

        return configuration.CreateLogger();
    }

    private static void AddCategorySink(LoggerConfiguration configuration, string directory, LogCategory category)
    {
        configuration.WriteTo.Logger(loggerConfiguration => loggerConfiguration
            .Filter.ByIncludingOnly(logEvent => IsCategory(logEvent, category))
            .WriteTo.File(
                GetLogFilePath(directory, category),
                outputTemplate: OutputTemplate,
                encoding: Encoding.UTF8,
                shared: true,
                flushToDiskInterval: TimeSpan.FromSeconds(1)));
    }

    private static bool IsCategory(LogEvent logEvent, LogCategory category)
    {
        return logEvent.Properties.TryGetValue("LogCategory", out var property)
            && property is ScalarValue { Value: string categoryText }
            && string.Equals(categoryText, category.ToString(), StringComparison.Ordinal);
    }
    private static string BuildContent(string message, string? source, object? details)
    {
        var content = string.IsNullOrWhiteSpace(source)
            ? message
            : $"[{source.Trim()}] {message}";

        if (details is not null)
        {
            content += $" | {JsonSerializer.Serialize(details, JsonOptions)}";
        }

        return content;
    }

    private static IReadOnlyList<string> ReadLastLines(string filePath, int maxLines)
    {
        var recentLines = new Queue<string>(maxLines);
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        while (reader.ReadLine() is { } line)
        {
            if (recentLines.Count == maxLines)
            {
                recentLines.Dequeue();
            }

            recentLines.Enqueue(line);
        }

        return recentLines.ToList();
    }

    private static bool TryParseLine(string line, LogCategory category, out LogEntry entry)
    {
        entry = null!;
        var parts = line.Split(" | ", 3, StringSplitOptions.None);
        if (parts.Length != 3
            || !DateTimeOffset.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp))
        {
            return false;
        }

        entry = new LogEntry(timestamp, category, parts[1], parts[2]);
        return true;
    }

    private static void EnsureLogFilesExist(string directory)
    {
        foreach (var category in Enum.GetValues<LogCategory>())
        {
            var filePath = GetLogFilePath(directory, category);
            using var stream = new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
        }
    }
    private static string GetLogFilePath(string directory, LogCategory category)
    {
        return Path.Combine(directory, GetFileName(category));
    }

    private static string GetFileName(LogCategory category)
    {
        return category switch
        {
            LogCategory.Operation => "操作日志.log",
            LogCategory.Alarm => "报警日志.log",
            LogCategory.Debug => "调试日志.log",
            LogCategory.Communication => "通讯日志.log",
            LogCategory.Process => "流程日志.log",
            _ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
        };
    }

    private static string NormalizeUser(string? userName)
    {
        return string.IsNullOrWhiteSpace(userName) ? "SYSTEM" : userName.Trim();
    }

    private TimeSpan GetDelayUntilNextDay()
    {
        var now = _dateTimeProvider();
        var nextDay = now.Date.AddDays(1);
        var delay = nextDay - now;
        return delay > TimeSpan.Zero ? delay : TimeSpan.FromMinutes(1);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}