using System.IO;
using System.Text.Json;

namespace Common.Persistence;

public sealed class JsonFileStore<T> where T : class, new()
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly string? _legacyFilePath;

    public JsonFileStore(string filePath, string? legacyFilePath = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Configuration path cannot be empty.", nameof(filePath));
        }

        FilePath = Path.GetFullPath(filePath);
        _legacyFilePath = legacyFilePath is null ? null : Path.GetFullPath(legacyFilePath);
    }

    public string FilePath { get; }

    public T Load(Func<T>? defaultFactory = null)
    {
        if (!File.Exists(FilePath))
        {
            if (_legacyFilePath is not null && File.Exists(_legacyFilePath))
            {
                // 仅在新文件不存在时迁移旧配置，并保留旧文件供恢复。
                var migrated = ReadDocument(_legacyFilePath);
                Save(migrated);
                return migrated;
            }
            var defaultDocument = CreateDefault(defaultFactory);
            Save(defaultDocument);
            return defaultDocument;
        }

        return ReadDocument(FilePath);
    }

    /// <summary>只读取已有文件，缺失或损坏时抛出异常，不创建默认文件或执行迁移。</summary>
    public T LoadExisting() => ReadDocument(FilePath);

    private static T ReadDocument(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions)
                ?? throw new JsonException("配置内容不能为 null。");
        }
        catch (JsonException exception)
        {
            // 损坏配置必须保留供恢复；以文件读取错误交给现有界面错误边界处理。
            throw new IOException($"配置文件格式无效：{path}", exception);
        }
    }

    public void Save(T document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // 先写入同目录临时文件，再替换目标文件，避免写入失败截断上次保存的配置。
        var json = JsonSerializer.Serialize(document, JsonOptions);
        var temporaryPath = FilePath + $".{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using var writer = new StreamWriter(stream, leaveOpen: true);
                writer.Write(json);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporaryPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static T CreateDefault(Func<T>? defaultFactory)
    {
        return defaultFactory?.Invoke() ?? new T();
    }
}
