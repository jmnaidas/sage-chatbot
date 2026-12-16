using System;
using System.Linq;
using System.Text.Json;

namespace Sage.Desktop;

public enum Presentation { Widget, Mini, Full, Hidden }
public readonly record struct Bounds(double X, double Y, double Width, double Height)
{
    public bool Valid => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) && double.IsFinite(Height) && Width > 0 && Height > 0;
    public static Bounds Clamp(Bounds desired, Bounds area)
    {
        if (!area.Valid) throw new ArgumentException("Invalid work area");
        if (!desired.Valid) desired = new Bounds(area.X + 24, area.Y + 24, 420, 600);
        var w = Math.Min(desired.Width, area.Width); var h = Math.Min(desired.Height, area.Height);
        return new Bounds(Math.Clamp(desired.X, area.X, area.X + area.Width - w), Math.Clamp(desired.Y, area.Y, area.Y + area.Height - h), w, h);
    }
}
public sealed class PresentationState
{
    public Presentation Current { get; private set; } = Presentation.Widget;
    public Presentation LastContent { get; private set; } = Presentation.Mini;
    public void Change(Presentation mode) { Current = mode; if (mode is Presentation.Mini or Presentation.Full) LastContent = mode; }
    public void Restore() => Change(LastContent);
}
public static class BridgeRules
{
    public const string Origin = "https://localhost:7243";
    public static bool Trusted(string? uri) => Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.GetLeftPart(UriPartial.Authority) == Origin && u.UserInfo == "";
    public static string? Parse(string json, string source)
    {
        if (!Trusted(source) || json.Length > 256) return null;
        try
        {
            using var doc = JsonDocument.Parse(json); var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 2 || !root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version != 1 || !root.TryGetProperty("command", out var c) || c.ValueKind != JsonValueKind.String) return null;
            return c.GetString() is "mini" or "full" or "widget" or "topmost" or "lock" or "reset" or "ready" or "buddy-idle" or "buddy-locked" or "buddy-thinking" or "buddy-generating" or "buddy-cancelling" or "buddy-error" or "motion-off" or "motion-auto" ? c.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}
