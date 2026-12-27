using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NotifPanel.Core;

/// <summary>Loads and saves one object as a JSON file: readable, or encrypted if given a way to lock and unlock it.</summary>
public sealed class JsonFile<T>(string path, Func<byte[], byte[]>? locked = null, Func<byte[], byte[]>? unlocked = null) where T : class, new()
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public T Load()
    {
        if (!File.Exists(path)) return new T();
        try
        {
            return JsonSerializer.Deserialize<T>(unlocked == null ? File.ReadAllText(path) : Encoding.UTF8.GetString(unlocked(File.ReadAllBytes(path))), Options) ?? new T();
        }
        catch (Exception e) when (e is JsonException or CryptographicException)
        {
            // Keep the unreadable file so nothing is lost, and carry on with defaults.
            File.Move(path, path + ".broken", overwrite: true);
            return new T();
        }
    }

    /// <summary>Writes a temporary file first, so a crash can't leave half a file behind.</summary>
    public void Save(T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Options));
        File.WriteAllBytes(temp, locked == null ? bytes : locked(bytes));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Deletes the file and any leftover copy of it.</summary>
    public void Delete()
    {
        foreach (var file in new[] { path, path + ".tmp", path + ".broken" }) File.Delete(file);
    }
}
