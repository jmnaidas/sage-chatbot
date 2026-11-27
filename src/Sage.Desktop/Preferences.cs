using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Sage.Desktop;

internal sealed class Preferences
{
    internal static string DataPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sage", "M1A");
    public Dictionary<string, Bounds> Windows { get; set; } = new();
    public bool MiniTopmost { get; set; }
    internal static Preferences Load()
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Path.Combine(DataPath, "windows.json"))) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }
    internal void Save()
    {
        try { Directory.CreateDirectory(DataPath); var p = Path.Combine(DataPath, "windows.json"); File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this)); File.Move(p + ".tmp", p, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Preferences failure must not crash the app. */ }
    }
}
