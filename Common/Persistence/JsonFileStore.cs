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

    public JsonFileStore(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("Configuration path cannot be empty.", nameof(filePath));
        }

        FilePath = Path.GetFullPath(filePath);
    }

    public string FilePath { get; }

    public T Load(Func<T>? defaultFactory = null)
    {
        if (!File.Exists(FilePath))
        {
            var defaultDocument = CreateDefault(defaultFactory);
            Save(defaultDocument);
            return defaultDocument;
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<T>(json, JsonOptions) ?? CreateDefault(defaultFactory);
        }
        catch (JsonException)
        {
            var defaultDocument = CreateDefault(defaultFactory);
            Save(defaultDocument);
            return defaultDocument;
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

        // Write beside the destination, then atomically replace it. A failed write must
        // never truncate the last saved configuration.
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
