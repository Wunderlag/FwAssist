using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization;
using FwAssist.AppLogic.Services;

namespace FwAssist.App.Browser;

/// <summary>
/// A helper's small values in the browser's <c>localStorage</c>, all of them as one JSON text under
/// one key. One key makes a write of several values all or nothing, which is what
/// <see cref="IHelperSettings"/> asks for, and <c>localStorage</c> is synchronous, so a value is
/// stored when <see cref="Set(string, string)"/> returns.
/// </summary>
internal sealed partial class LocalStorageSettings : IHelperSettings
{
    private readonly string _storageKey;
    private readonly Dictionary<string, string> _values;

    public LocalStorageSettings(string storageKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        _storageKey = storageKey;
        _values = Load(storageKey);
    }

    public string? Get(string key) => _values.GetValueOrDefault(key);

    public void Set(string key, string value)
    {
        _values[key] = value;
        _ = TrySave();
    }

    public void Set(IReadOnlyList<KeyValuePair<string, string>> values) => _ = TrySetNow(values);

    public bool TrySetNow(IReadOnlyList<KeyValuePair<string, string>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (key, value) in values)
        {
            _values[key] = value;
        }

        return TrySave();
    }

    // What cannot be read is treated as nothing stored: the app has to start either way.
    private static Dictionary<string, string> Load(string storageKey)
    {
        try
        {
            if (GetItem(storageKey) is { } json
                && JsonSerializer.Deserialize(json, SettingsJson.Default.DictionaryStringString) is { } stored)
            {
                return new Dictionary<string, string>(stored, StringComparer.Ordinal);
            }
        }
        catch (Exception e) when (e is JsonException or JSException)
        {
        }

        return new Dictionary<string, string>(StringComparer.Ordinal);
    }

    // Safari refuses the write when the site's storage is full or blocked.
    private bool TrySave()
    {
        try
        {
            SetItem(_storageKey, JsonSerializer.Serialize(_values, SettingsJson.Default.DictionaryStringString));
            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    [JSImport("globalThis.localStorage.getItem")]
    private static partial string? GetItem(string key);

    [JSImport("globalThis.localStorage.setItem")]
    private static partial void SetItem(string key, string value);

    [JsonSerializable(typeof(Dictionary<string, string>))]
    private sealed partial class SettingsJson : JsonSerializerContext;
}
