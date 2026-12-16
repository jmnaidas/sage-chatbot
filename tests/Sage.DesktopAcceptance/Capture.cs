using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

internal static partial class Program
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr handle,IntPtr dc,uint flags);
    private static void CaptureOwned(string name)
    {
        var window=Field<Window>("content");
        var bounds=Read(window);
        using var bmp=new System.Drawing.Bitmap((int)bounds.Width,(int)bounds.Height);
        using(var g=System.Drawing.Graphics.FromImage(bmp)){
            var dc=g.GetHdc();
            try {if(!PrintWindow(new WindowInteropHelper(window).Handle,dc,2))return;}
            finally {g.ReleaseHdc(dc);}
        }
        bmp.Save(Path.Combine(directory,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
    }
    private static async Task Sample(CoreWebView2 core,string mode,int ms)
    {
        using var desktop=Process.GetCurrentProcess();
        var web=core.Environment.GetProcessInfos().Select(info=>Process.GetProcessById(info.ProcessId)).ToList();
        var before=desktop.TotalProcessorTime.TotalMilliseconds;
        var cpu=web.Sum(p=>p.TotalProcessorTime.TotalMilliseconds);
        var clock=Stopwatch.StartNew();
        await Task.Delay(ms);
        desktop.Refresh();
        foreach(var process in web)process.Refresh();
        if(web.All(p=>!p.HasExited))
            Console.WriteLine($"{mode} {clock.ElapsedMilliseconds} ms, WPF {desktop.WorkingSet64/1048576.0:F1} MiB, WebView2 {web.Sum(p=>p.WorkingSet64)/1048576.0:F1} MiB, CPU ms {desktop.TotalProcessorTime.TotalMilliseconds-before:F0} + {web.Sum(p=>p.TotalProcessorTime.TotalMilliseconds)-cpu:F0}");
        foreach(var process in web)process.Dispose();
    }
}
