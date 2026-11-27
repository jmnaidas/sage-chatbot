using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Sage.Desktop;

// Opt-in local integration probe. Uses the production App and event handlers with
// an isolated preferences/WebView2 directory. Never load an owner's browser profile.
internal static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static App app = null!;
    private static readonly List<string> checks = new();
    private static string directory = "";
    private static string phase = "";
    private static int result = 1;
    private static T Field<T>(string name) => (T)typeof(App).GetField(name, Private)!.GetValue(app)!;
    private static object? Call(string name, params object[] args) => typeof(App).GetMethod(name, Private)!.Invoke(app, args);
    private static void Check(bool condition, string label)
    { if (!condition) throw new InvalidOperationException(label); checks.Add(label); Console.WriteLine("PASS " + label); }
    private static async Task Until(Func<Task<bool>> condition)
    { for (int i = 0; i < 150; i++) { if (await condition()) return; await Task.Delay(100); } throw new TimeoutException("Probe condition timed out"); }
    private static Bounds Read(Window window) => (Bounds)typeof(App).Assembly.GetType("Sage.Desktop.Native")!.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [window])!;
    private static void Place(Window window, Bounds bounds) => typeof(App).Assembly.GetType("Sage.Desktop.Native")!.GetMethod("Place", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [window, bounds]);
    private static IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i=0; i<VisualTreeHelper.GetChildrenCount(parent); i++)
        { var child=VisualTreeHelper.GetChild(parent,i); if(child is T item) yield return item; foreach(var nested in Children<T>(child)) yield return nested; }
    }

    [STAThread] private static int Main(string[] args)
    {
        if (args.Length != 2 || args[1] is not ("save" or "restore" or "corrupt" or "offscreen" or "monitors" or "security"))
        { Console.Error.WriteLine("Usage: Sage.DesktopAcceptance <isolated-directory> save|restore|corrupt|offscreen|monitors|security"); return 2; }
        directory=Path.GetFullPath(args[0]); phase=args[1];
        var ownerDirectory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Sage","M1A");
        if (directory.Equals(ownerDirectory,StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(directory).StartsWith("Sage-Acceptance-",StringComparison.Ordinal))
            throw new InvalidOperationException("Use a dedicated Sage-Acceptance-* directory, never owner state.");
        Directory.CreateDirectory(directory);
        app=(App)Activator.CreateInstance(typeof(App),Private,null,[directory],null)!;
        app.Dispatcher.BeginInvoke(new Action(async () =>
        {
            try
            {
                await Until(() => Task.FromResult(Field<WebView2>("web") != null));
                Call("ShowMode",Presentation.Mini); // Load the WPF WebView2 visual, as opening Mini does normally.
                await Until(() => Task.FromResult(Field<bool>("initialized")));
                var core=Field<WebView2>("web").CoreWebView2;
                await Until(async () => await core.ExecuteScriptAsync("document.readyState === 'complete' && !!window.sageLock") == "true");
                await Until(() => Task.FromResult(!Field<bool>("nativeLocked")));
                Console.WriteLine("WebView2 runtime " + core.Environment.BrowserVersionString);
                if(phase=="security") await Security(core);
                else if(phase=="monitors") await Monitors();
                else PositionAndKeyboard();
                result=0;
            }
            catch(Exception error) { Console.Error.WriteLine(error); }
            finally
            {
                File.WriteAllText(Path.Combine(directory,phase+"-result.json"),JsonSerializer.Serialize(new { phase, passed=result==0, checks },new JsonSerializerOptions{WriteIndented=true}));
                await (Task)Call("ExitAsync")!;
            }
        }));
        app.Run();
        return result;
    }

    private static void PositionAndKeyboard()
    {
        Call("ShowMode",Presentation.Widget);
        var widget=Field<Window>("widget");
        if(phase=="save")
        {
            Place(widget,new Bounds(312,247,56,56));
            widget.Activate(); var button=(Button)widget.Content;
            Check(button.Focus() && button.IsKeyboardFocused,"widget accepts keyboard focus");
            var before=Read(widget);
            button.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(widget),0,Key.Right){RoutedEvent=Keyboard.PreviewKeyDownEvent});
            Check(Read(widget).X==before.X+10,"routed Right key moves widget ten physical pixels");
            File.WriteAllText(Path.Combine(directory,"expected.json"),JsonSerializer.Serialize(Read(widget)));
            Check(true,"position set; production ExitAsync will persist before process termination");
        }
        else if(phase=="restore")
        {
            var expected=JsonSerializer.Deserialize<Bounds>(File.ReadAllText(Path.Combine(directory,"expected.json")));
            Check(Read(widget)==expected,"separate application process restores widget position after complete Exit");
            var button=(Button)widget.Content; widget.Activate(); button.Focus();
            button.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(widget),0,Key.Enter){RoutedEvent=Keyboard.KeyDownEvent});
            Check(Field<PresentationState>("state").Current==Presentation.Mini,"routed Enter key opens Mini from focused Buddy");
            var content=Field<Window>("content");
            var controls=Children<Button>(content).Where(b=>b.ToolTip is string).ToArray();
            Check(controls.Length==4,"four native header controls found");
            foreach(var control in controls) Check(control.Focusable && control.IsTabStop && control.Focus(),"native control keyboard focus: "+control.ToolTip);
            var pin=Field<Button>("pinButton"); pin.Focus(); var pinned=content.Topmost;
            pin.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(content),0,Key.Enter){RoutedEvent=Keyboard.KeyDownEvent});
            Check(content.Topmost!=pinned,"routed Enter activates native Pin");
            var collapse=controls.Single(b=>(string)b.ToolTip=="Collapse to Buddy");
            collapse.Focus();
            collapse.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(content),0,Key.Enter){RoutedEvent=Keyboard.KeyDownEvent});
            Check(widget.IsKeyboardFocusWithin,"keyboard collapse transfers focus to Buddy without a mouse");
        }
        else
        {
            var actual=Read(widget);
            var native=typeof(App).Assembly.GetType("Sage.Desktop.Native")!;
            var work=((ValueTuple<Bounds,double>)native.GetMethod("Work",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[actual])!).Item1;
            Check(actual.Valid && actual.X>=work.X && actual.Y>=work.Y && actual.X+actual.Width<=work.X+work.Width && actual.Y+actual.Height<=work.Y+work.Height,
                phase+" preferences recover to visible actual monitor work area");
        }
    }

    private static async Task Monitors()
    {
        Call("ShowMode",Presentation.Widget);
        var widget=Field<Window>("widget");
        var native=typeof(App).Assembly.GetType("Sage.Desktop.Native")!;
        int index=0;
        foreach(var screen in System.Windows.Forms.Screen.AllScreens)
        {
            var work=screen.WorkingArea;
            var desired=new Bounds(work.X+40,work.Y+40,56,56);
            var area=((ValueTuple<Bounds,double>)native.GetMethod("Work",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[desired])!);
            Place(widget,desired with{Width=56*area.Item2,Height=56*area.Item2});
            await Task.Delay(300);
            var actual=Read(widget);
            Check(actual.X>=work.Left && actual.Y>=work.Top && actual.X+actual.Width<=work.Right && actual.Y+actual.Height<=work.Bottom,$"actual display {++index}: widget stays inside work area");
            Check(Math.Abs(actual.Width-56*area.Item2)<=1,$"actual display {index}: widget size follows current scale {area.Item2:0.##}");
        }
    }

    private static async Task Security(CoreWebView2 core)
    {
        Call("ShowMode",Presentation.Mini);
        var password=Environment.GetEnvironmentVariable("Sage__OwnerPassword") ?? throw new InvalidOperationException("Ephemeral API test credential required");
        var login="(async()=>{const c=await(await fetch('/api/auth/csrf')).json();const r=await fetch('/api/auth/login',{method:'POST',headers:{'Content-Type':'application/json','X-CSRF-TOKEN':c.token},body:JSON.stringify({userName:'owner',password:"+JsonSerializer.Serialize(password)+"})});window.__probeLogin=r.status;})();";
        await core.ExecuteScriptAsync(login);
        await Until(async()=>await core.ExecuteScriptAsync("window.__probeLogin") == "200");
        var cookies=await core.CookieManager.GetCookiesAsync(BridgeRules.Origin);
        var auth=cookies.Single(c=>c.Name=="__Host-Sage.Spike");
        Check(auth.IsHttpOnly && auth.IsSecure && auth.SameSite==CoreWebView2CookieSameSiteKind.Strict,"actual authenticated cookie is Secure, HttpOnly and Strict");
        Check(!core.Settings.AreHostObjectsAllowed,"production host objects disabled");
        using var target=new ControlledTarget();
        int blocked=0,popups=0;
        core.NavigationStarting+=(_,e)=>{if(!BridgeRules.Trusted(e.Uri) && e.Cancel) blocked++;};
        core.NewWindowRequested+=(_,e)=>{if(e.Handled)popups++;};
        await core.ExecuteScriptAsync("window.__sageProbeCanary='synthetic-conversation-canary';");
        core.Navigate(target.Url+"blocked");
        await Until(()=>Task.FromResult(blocked>0));
        Check(BridgeRules.Trusted(core.Source),"external top-level navigation cancelled by production handler");
        Check(await core.ExecuteScriptAsync("window.__sageProbeCanary") == "\"synthetic-conversation-canary\"","trusted document remains intact after blocked navigation");
        await core.ExecuteScriptAsync("window.open("+JsonSerializer.Serialize(target.Url+"popup")+",'_blank')");
        await Until(()=>Task.FromResult(popups>0));
        Check(popups>0,"production popup handler consumes new-window request");
        await core.ExecuteScriptAsync("window.__cspBlocks=0;document.addEventListener('securitypolicyviolation',()=>window.__cspBlocks++);var f=document.createElement('iframe');f.src="+JsonSerializer.Serialize(target.Url+"frame")+";document.body.appendChild(f);fetch("+JsonSerializer.Serialize(target.Url+"leak?canary=synthetic-conversation-canary")+").catch(()=>{});");
        await Until(async()=>int.TryParse(await core.ExecuteScriptAsync("window.__cspBlocks"),out var n)&&n>=2);
        Console.WriteLine("Controlled target requests: " + string.Join(", ",target.RequestLines));
        Check(target.Requests==0,"CSP/frame and navigation policies prevent requests to controlled unauthorized origin");

        // A separate adversarial WebView2 shares only this isolated test profile.
        // Forward actual foreign-origin WebMessage event arguments to the exact
        // production receiver, exercising rejection even if ingress were reached.
        var attacker=new WebView2(); var window=new Window{Title="Sage isolated security probe",Width=360,Height=200,Content=attacker,ShowInTaskbar=false};
        window.Show();
        try
        {
            await attacker.EnsureCoreWebView2Async(core.Environment);
            int rejected=0; bool unreadable=false; int unauthorized=0;
            attacker.CoreWebView2.WebResourceResponseReceived+=(_,e)=>{if(e.Request.Uri.StartsWith(BridgeRules.Origin+"/api/auth/session"))unauthorized=e.Response.StatusCode;};
            attacker.CoreWebView2.WebMessageReceived+=(_,e)=>
            {
                using var message=JsonDocument.Parse(e.WebMessageAsJson);
                if(message.RootElement.TryGetProperty("audit",out var audit)){unreadable=audit.GetString()=="unreadable";return;}
                var previous=Field<PresentationState>("state").Current;
                var pinned=Field<Window>("content").Topmost;
                Call("ReceiveNativeMessage",e.WebMessageAsJson,e.Source);
                if(!BridgeRules.Trusted(e.Source) && Field<TextBlock>("banner").Text=="Rejected invalid native message." && previous==Field<PresentationState>("state").Current && pinned==Field<Window>("content").Topmost)rejected++;
            };
            attacker.CoreWebView2.Navigate(target.Url);
            try { await Until(()=>Task.FromResult(rejected==7 && unreadable)); }
            catch { Console.WriteLine($"Foreign probe diagnostics: rejected={rejected}, unreadable={unreadable}, status={unauthorized}, requests={string.Join(", ",target.RequestLines)}"); throw; }
            Check(rejected==7,"seven actual foreign-origin WebMessages rejected by production receiver; no privileged command executed");
            Check(unreadable && unauthorized!=200,"foreign-origin credentialed fetch exposes no readable response or observed authenticated success");
            Console.WriteLine("Foreign fetch response status: " + (unauthorized==0 ? "not surfaced by runtime (fetch rejected); no HTTP 401 claim" : unauthorized.ToString()));
            var foreignCookies=await attacker.CoreWebView2.CookieManager.GetCookiesAsync(target.Url);
            Check(foreignCookies.All(c=>!c.Name.StartsWith("__Host-Sage",StringComparison.Ordinal)),"no Sage authentication cookies are scoped to the controlled foreign origin");
            Check(await attacker.CoreWebView2.ExecuteScriptAsync("document.cookie.includes('__Host-Sage')") == "false","foreign document cannot read Sage authentication cookies");
            Check(await core.ExecuteScriptAsync("window.__sageProbeCanary") == "\"synthetic-conversation-canary\"","trusted synthetic conversation canary remains in trusted document");
        }
        finally { attacker.Dispose(); window.Close(); }
    }

    private sealed class ControlledTarget : IDisposable
    {
        private readonly TcpListener listener=new(IPAddress.Loopback,0);
        private readonly CancellationTokenSource stop=new();
        private int requests;
        public System.Collections.Concurrent.ConcurrentQueue<string> RequestLines { get; } = new();
        public int Requests=>Volatile.Read(ref requests);
        public string Url { get; }
        public ControlledTarget(){listener.Start();Url=$"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";_ = Serve();}
        private async Task Serve()
        {
            try { while(!stop.IsCancellationRequested)
            {
                using var client=await listener.AcceptTcpClientAsync(stop.Token);
                using var stream=client.GetStream();
                using var reader=new StreamReader(stream,Encoding.ASCII,false,1024,leaveOpen:true);
                var firstLine=await reader.ReadLineAsync(stop.Token);
                if(firstLine==null)continue; // Chromium may open a speculative connection without issuing HTTP.
                RequestLines.Enqueue(firstLine);
                while(await reader.ReadLineAsync(stop.Token) is { Length: > 0 }) { }
                Interlocked.Increment(ref requests);
                const string html="<!doctype html><title>Controlled untrusted test origin</title><script>for(const command of ['ready','mini','full','widget','topmost','reset','lock'])chrome.webview.postMessage({version:1,command});fetch('https://localhost:7243/api/auth/session',{credentials:'include'}).then(r=>r.text()).then(()=>chrome.webview.postMessage({audit:'readable'})).catch(()=>chrome.webview.postMessage({audit:'unreadable'}));</script>";
                var body=Encoding.UTF8.GetBytes(html);var header=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");await stream.WriteAsync(header,stop.Token);await stream.WriteAsync(body,stop.Token);
            }}catch(Exception e)when(e is OperationCanceledException or IOException or SocketException) { }
        }
        public void Dispose(){stop.Cancel();listener.Stop();stop.Dispose();}
    }
}
