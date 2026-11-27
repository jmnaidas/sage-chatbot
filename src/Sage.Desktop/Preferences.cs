using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Sage.Desktop;

internal sealed class Preferences
{
    internal static string DataPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sage", "M1A");
    internal string StorageDirectory { get; private set; } = DataPath;
    public Dictionary<string, Bounds> Windows { get; set; } = new();
    public bool MiniTopmost { get; set; }
    internal static Preferences Load(string? directory = null)
    {
        directory ??= DataPath;
        Preferences result;
        try { result = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Path.Combine(directory, "windows.json"))) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { result = new(); }
        result.StorageDirectory = directory;
        result.Windows ??= new();
        foreach (var key in new List<string>(result.Windows.Keys))
            if (key is not ("Widget" or "Mini" or "Full") || !result.Windows[key].Valid) result.Windows.Remove(key);
        return result;
    }
    internal void Save()
    {
        try { Directory.CreateDirectory(StorageDirectory); var p = Path.Combine(StorageDirectory, "windows.json"); File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this)); File.Move(p + ".tmp", p, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Preferences failure must not crash the app. */ }
    }
}
