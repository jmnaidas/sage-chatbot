using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Sage.Desktop;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct MinMaxInfo { public Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h, out Rect rect);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr MonitorFromRect(ref Rect rect, uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] internal static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    internal static Bounds Read(Window w)
    {
        GetWindowRect(new WindowInteropHelper(w).Handle, out var r); return new Bounds(r.Left, r.Top, r.Right-r.Left, r.Bottom-r.Top);
    }
    internal static (Bounds Area, double Scale) Work(Bounds desired)
    {
        var r = new Rect { Left = desired.Valid ? (int)Math.Clamp(desired.X, -100000, 100000) : 0, Top = desired.Valid ? (int)Math.Clamp(desired.Y, -100000, 100000) : 0 };
        r.Right = r.Left + 1; r.Bottom = r.Top + 1;
        var monitor = MonitorFromRect(ref r, 2); var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(monitor, ref info); GetDpiForMonitor(monitor, 0, out var dpi, out _);
        return (new Bounds(info.Work.Left, info.Work.Top, info.Work.Right-info.Work.Left, info.Work.Bottom-info.Work.Top), dpi > 0 ? dpi / 96.0 : 1);
    }
    internal static void Place(Window w, Bounds desired)
    {
        var (area, _) = Work(desired); var b = Bounds.Clamp(desired, area);
        SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, (int)b.X, (int)b.Y, (int)b.Width, (int)b.Height, 0x0014);
    }
    internal static void ConstrainMaximizedBounds(IntPtr hwnd, IntPtr data)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info)) return;
        var bounds = Marshal.PtrToStructure<MinMaxInfo>(data);
        bounds.MaxPosition = new Point { X = info.Work.Left-info.Monitor.Left, Y = info.Work.Top-info.Monitor.Top };
        bounds.MaxSize = new Point { X = info.Work.Right-info.Work.Left, Y = info.Work.Bottom-info.Work.Top };
        Marshal.StructureToPtr(bounds, data, false);
    }
}
