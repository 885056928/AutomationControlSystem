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

        File.WriteAllText(FilePath, JsonSerializer.Serialize(document, JsonOptions));
    }

    private static T CreateDefault(Func<T>? defaultFactory)
    {
        return defaultFactory?.Invoke() ?? new T();
    }
}