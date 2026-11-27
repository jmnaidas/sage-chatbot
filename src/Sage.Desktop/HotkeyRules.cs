using System;
using System.Collections.Generic;
using System.Linq;

namespace Sage.Desktop;

public sealed record HotkeyBinding(string Label, uint Modifiers, uint Key)
{
    public static readonly HotkeyBinding Default = new("Ctrl+Shift+Space", 6, 32);
    public static readonly HotkeyBinding Alternative = new("Ctrl+Alt+Space", 3, 32);
    public static HotkeyBinding? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Default;
        var parts = value.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts.Distinct(StringComparer.OrdinalIgnoreCase).Count() != parts.Length) return null;
        uint modifiers = 0;
        foreach (var part in parts[..^1])
        {
            var flag = part.ToUpperInvariant() switch { "CTRL" => 2u, "SHIFT" => 4u, "ALT" => 1u, _ => 0u };
            if (flag == 0) return null;
            modifiers |= flag;
        }
        if ((modifiers & 3) == 0) return null;
        var key = parts[^1].ToUpperInvariant();
        uint code = key == "SPACE" ? 32u : key.Length == 1 && key[0] is >= 'A' and <= 'Z' ? key[0] :
            key.StartsWith('F') && int.TryParse(key[1..], out var f) && f is >= 1 and <= 12 ? (uint)(111 + f) : 0;
        if (code == 0) return null;
        var labels = new List<string>();
        if ((modifiers & 2) != 0) labels.Add("Ctrl");
        if ((modifiers & 4) != 0) labels.Add("Shift");
        if ((modifiers & 1) != 0) labels.Add("Alt");
        labels.Add(code == 32 ? "Space" : key);
        return new(string.Join('+', labels), modifiers, code);
    }
}

public sealed record HotkeyAttempt(HotkeyBinding Binding, bool Success, int Error);
public sealed record HotkeySelection(HotkeyBinding? Active, IReadOnlyList<HotkeyAttempt> Attempts);
public static class HotkeyRules
{
    public static HotkeySelection Register(HotkeyBinding preferred, Func<HotkeyBinding, (bool Success, int Error)> register)
    {
        var attempts = new List<HotkeyAttempt>();
        var fallback = preferred == HotkeyBinding.Alternative ? HotkeyBinding.Default : HotkeyBinding.Alternative;
        foreach (var binding in new[] { preferred, fallback })
        {
            var result = register(binding);
            attempts.Add(new(binding, result.Success, result.Error));
            if (result.Success) return new(binding, attempts);
            // Only a genuine conflict permits substitution. Other failures need diagnosis.
            if (result.Error != 1409) break;
        }
        return new(null, attempts);
    }
}
