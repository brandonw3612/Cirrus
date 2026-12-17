using System.Text.Json;
using System.Text.Json.Nodes;
using Cirrus.Base.Services.Abstract;
using Cirrus.DarwinBridge.Serialization;

namespace Cirrus.DarwinBridge.Services;

public class PreferenceAccessService : IPreferenceAccessService
{
    private readonly string _preferenceDirectory;
    private readonly Lock _syncLock = new Lock();
    private readonly JsonObject _entries;

    public PreferenceAccessService(string preferenceDirectory)
    {
        Directory.CreateDirectory(preferenceDirectory);
        _preferenceDirectory = preferenceDirectory;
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
                preferencePath = preferencePath.Replace('/', '.').Replace('\\', '.');
                var filePath = Path.Join(_preferenceDirectory, preferencePath);
                if (typeof(T) != typeof(string) || !File.Exists(filePath))
                {
                    value = default;
                    return false;
                }
                value = File.ReadAllText(filePath) is T text ? text : default;
                return true;
            }
            value = default;
            if (!_entries.TryGetPropertyValue(preferencePath, out JsonNode? node)
                || node is null)
            {
                return false;
            }
            try
            {
                if (node.Deserialize(typeof(T), PreferenceSericon.Default) is not T v) return false;
                value = v;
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
                preferencePath = preferencePath.Replace('/', '.').Replace('\\', '.');
                var filePath = Path.Join(_preferenceDirectory, preferencePath);
                if (value is null)
                {
                    if (File.Exists(filePath)) File.Delete(filePath);
                    return;
                }
                if (value is not string text)
                    throw new InvalidOperationException("Large preference values must be of type string. " +
                                                        "Preference path: " + preferencePath);
                File.WriteAllText(filePath, text);
                return;
            }
            if (value is null)
            {
                _entries.Remove(preferencePath);
            }
            else
            {
                var node = JsonSerializer.SerializeToNode(value, typeof(T), PreferenceSericon.Default) ??
                           new JsonObject();
                _entries[preferencePath] = node;
            }
            PersistLocked();
        }
    }

    public void RemoveValue(string preferencePath, bool isLarge = false)
    {
        lock (_syncLock)
        {
            if (isLarge)
            {
                preferencePath = preferencePath.Replace('/', '.').Replace('\\', '.');
                var filePath = Path.Join(_preferenceDirectory, preferencePath);
                if (File.Exists(filePath)) File.Delete(filePath);
                return;
            }
            _entries.Remove(preferencePath);
            PersistLocked();
        }
    }
    
    private JsonObject LoadEntries()
    {
        var filePath = Path.Join(_preferenceDirectory, "main.json");
        if (!File.Exists(filePath)) return new JsonObject();
        try
        {
            string json = File.ReadAllText(filePath);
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
        string tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        string json = _entries.ToJsonString();
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, filePath, overwrite: true);
    }
}