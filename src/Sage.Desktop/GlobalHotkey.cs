using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Interop;

namespace Sage.Desktop;

internal sealed class GlobalHotkey : IDisposable
{
    private const int Id = 0x5347;
    private readonly HwndSource source;
    private readonly Action activate;
    private readonly string dataDirectory;
    internal HotkeySelection Selection { get; }
    internal string Description { get; }
    internal GlobalHotkey(Action activate, string? dataDirectory = null)
    {
        this.activate = activate;
        this.dataDirectory = dataDirectory ?? Preferences.DataPath;
        // A message-only HWND lives for the application lifetime, independently of visible windows.
        source = new HwndSource(new HwndSourceParameters("Sage hotkey receiver") { ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 0, Height = 0 });
        source.AddHook(Hook);
        var configured = Environment.GetEnvironmentVariable("SAGE_HOTKEY");
        var preferred = HotkeyBinding.Parse(configured);
        Selection = preferred == null ? new(null, Array.Empty<HotkeyAttempt>()) : HotkeyRules.Register(preferred, binding =>
        {
            var success = Native.RegisterHotKey(source.Handle, Id, binding.Modifiers | 0x4000, binding.Key);
            var error = success ? 0 : Marshal.GetLastWin32Error();
            WriteDiagnostic(new { kind = "registration", shortcut = binding.Label, success, error });
            return (success, error);
        });
        Description = preferred == null ? "Invalid SAGE_HOTKEY. Use Ctrl+Shift+Space, Ctrl+Alt+Space, or Ctrl/Alt with a letter/F-key. Restart after correcting it." :
            Selection.Active == null ? "Shortcut unavailable: " + string.Join("; ", Selection.Attempts.Select(x => $"{x.Binding.Label} (Win32 {x.Error})")) + ". Use the tray or launch Sage again." :
            Selection.Attempts.Count > 1 ? $"{preferred.Label} is occupied (Win32 1409). Using {Selection.Active.Label}." : $"Open Mini: {Selection.Active.Label}";
    }
    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0312 && wParam.ToInt32() == Id && Selection.Active is { } binding &&
            ((lParam.ToInt64() >> 16) & 0xffff) == binding.Key && (lParam.ToInt64() & 0xffff) == binding.Modifiers)
        {
            handled = true;
            WriteDiagnostic(new { kind = "activation", shortcut = binding.Label });
            source.Dispatcher.BeginInvoke(activate);
        }
        return IntPtr.Zero;
    }
    private void WriteDiagnostic(object value)
    {
        try { Directory.CreateDirectory(dataDirectory); DiagnosticLog.Append(Path.Combine(dataDirectory, "hotkey-diagnostics.jsonl"), JsonSerializer.Serialize(new { utc = DateTimeOffset.UtcNow, detail = value }) + Environment.NewLine); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
    public void Dispose()
    {
        if (Selection.Active != null) WriteDiagnostic(new { kind = "unregister", success = Native.UnregisterHotKey(source.Handle, Id) });
        source.RemoveHook(Hook); source.Dispose();
    }
}
