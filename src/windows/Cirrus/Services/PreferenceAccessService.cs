using System.Text.Json;
using System.Text.Json.Nodes;
using Cirrus.Base.Services.Abstract;
using Cirrus.Serialization;
using Cirrus.Utilities;

namespace Cirrus.Services;

public class PreferenceAccessService : IPreferenceAccessService
{
    private readonly string _preferenceDirectory;
    private readonly Lock _syncLock = new();
    private readonly JsonObject _entries;

    public PreferenceAccessService()
    {
        _preferenceDirectory = AppEnvironment.PreferencesFolder;
        _entries = LoadEntries();
    }

    public bool TryGetValue<T>(string preferencePath, out T? value, bool isLarge = false)
    {
        if (string.IsNullOrWhiteSpace(preferencePath))
            throw new ArgumentException("Preference path cannot be null or whitespace.", nameof(preferencePath));

        lock (_syncLock)
        {
            if (isLarge)
            {
                var filePath = GetLargeEntryPath(preferencePath);
                if (typeof(T) != typeof(string) || !File.Exists(filePath))
                {
                    value = default;
                    return false;
                }
                value = File.ReadAllText(filePath) is T text ? text : default;
                return true;
            }

            value = default;
            if (!_entries.TryGetPropertyValue(preferencePath, out var node) || node is null)
            {
                return false;
            }

            try
            {
                var targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
                if (node.Deserialize(targetType, AppSerializationContext.Default) is not T deserialized)
                    return false;
                value = deserialized;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public void SetValue<T>(string preferencePath, T? value, bool isLarge = false)
    {
        if (string.IsNullOrWhiteSpace(preferencePath))
            throw new ArgumentException("Preference path cannot be null or whitespace.", nameof(preferencePath));

        lock (_syncLock)
        {
            if (isLarge)
            {
                var filePath = GetLargeEntryPath(preferencePath);
                if (value is null)
                {
                    if (File.Exists(filePath)) File.Delete(filePath);
                    return;
                }
                if (value is not string text) return;
                WriteAtomic(filePath, text);
                return;
            }

            if (value is null)
            {
                _entries.Remove(preferencePath);
            }
            else
            {
                var targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
                var node = JsonSerializer.SerializeToNode(value, targetType, AppSerializationContext.Default)
                           ?? new JsonObject();
                _entries[preferencePath] = node;
            }

            PersistLocked();
        }
    }

    public void RemoveValue(string preferencePath, bool isLarge = false)
    {
        if (string.IsNullOrWhiteSpace(preferencePath)) return;

        lock (_syncLock)
        {
            if (isLarge)
            {
                var filePath = GetLargeEntryPath(preferencePath);
                if (File.Exists(filePath)) File.Delete(filePath);
                return;
            }

            if (!_entries.Remove(preferencePath)) return;
            PersistLocked();
        }
    }

    private string GetLargeEntryPath(string preferencePath)
    {
        var safeFileName = preferencePath.Replace('/', '.').Replace('\\', '.');
        return Path.Join(_preferenceDirectory, safeFileName);
    }

    private JsonObject LoadEntries()
    {
        var filePath = Path.Join(_preferenceDirectory, "main.json");
        if (!File.Exists(filePath)) return new JsonObject();
        try
        {
            var json = File.ReadAllText(filePath);
            return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }

    private void PersistLocked()
    {
        var filePath = Path.Join(_preferenceDirectory, "main.json");
        WriteAtomic(filePath, _entries.ToJsonString());
    }

    private static void WriteAtomic(string filePath, string content)
    {
        var tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(tempPath, content);
        File.Move(tempPath, filePath, overwrite: true);
    }
}
