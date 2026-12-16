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
internal static partial class Program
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
    { for (int i = 0; i < 450; i++) { if (await condition()) return; await Task.Delay(100); } throw new TimeoutException("Probe condition timed out"); }
    private static Bounds Read(Window window) => (Bounds)typeof(App).Assembly.GetType("Sage.Desktop.Native")!.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [window])!;
    private static void Place(Window window, Bounds bounds) => typeof(App).Assembly.GetType("Sage.Desktop.Native")!.GetMethod("Place", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [window, bounds]);
    private static IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i=0; i<VisualTreeHelper.GetChildrenCount(parent); i++)
        { var child=VisualTreeHelper.GetChild(parent,i); if(child is T item) yield return item; foreach(var nested in Children<T>(child)) yield return nested; }
    }

    [STAThread] private static int Main(string[] args)
    {
        if (args.Length != 2 || args[1] is not ("save" or "restore" or "corrupt" or "offscreen" or "monitors" or "security" or "ai"))
        { Console.Error.WriteLine("Usage: Sage.DesktopAcceptance <isolated-directory> save|restore|corrupt|offscreen|monitors|security|ai"); return 2; }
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
                else if(phase=="ai") await LocalAi(core);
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

    private static async Task LocalAi(CoreWebView2 core)
    {
        void Resources(string stage)
        {
            var desktop=System.Diagnostics.Process.GetCurrentProcess();
            var children=core.Environment.GetProcessInfos().Select(p=>
            {
                try{var process=System.Diagnostics.Process.GetProcessById(p.ProcessId);return new{kind=p.Kind.ToString(),workingSet=process.WorkingSet64,privateBytes=process.PrivateMemorySize64};}
                catch(ArgumentException){return new{kind=p.Kind.ToString(),workingSet=0L,privateBytes=0L};}
            }).ToArray();
            File.WriteAllText(Path.Combine(directory,"ai-"+stage+"-resources.json"),JsonSerializer.Serialize(new{stage,desktopWorkingSet=desktop.WorkingSet64,desktopPrivate=desktop.PrivateMemorySize64,webview=children},new JsonSerializerOptions{WriteIndented=true}));
        }
        Resources("idle");
        var password=Environment.GetEnvironmentVariable("Sage__OwnerPassword") ?? throw new InvalidOperationException("Ephemeral credential required");
        await core.ExecuteScriptAsync("window.__aiPost=async(path,body)=>{const c=await(await fetch('/api/auth/csrf')).json();return fetch(path,{method:'POST',headers:{'Content-Type':'application/json','X-CSRF-TOKEN':c.token},body:JSON.stringify(body)});};window.__aiPost('/api/auth/login',{userName:'owner',password:"+JsonSerializer.Serialize(password)+"}).then(r=>window.__aiLogin=r.status);");
        await Until(async()=>await core.ExecuteScriptAsync("window.__aiLogin") == "200");
        await core.ExecuteScriptAsync("window.__aiRun=async(prompt,mode='general',cancel=false)=>{window.__aiText='';window.__aiDone=false;window.__aiError=null;const id=crypto.randomUUID();try{const r=await window.__aiPost('/api/stream',{requestId:id,prompt,mode,scope:mode==='knowledge'?'synthetic-m1b-v1':''});const reader=r.body.getReader();const decoder=new TextDecoder();let stopped=false;while(true){const {done,value}=await reader.read();if(done)break;window.__aiText+=decoder.decode(value,{stream:true});if(cancel&&!stopped&&window.__aiText.includes('event: delta')){stopped=true;await window.__aiPost('/api/stream/'+id+'/cancel',{});}}}catch(e){window.__aiError=String(e);}finally{window.__aiDone=true;}};");
        async Task Finish()
        {
            for(var i=0;i<1400;i++){if(await core.ExecuteScriptAsync("window.__aiDone") == "true")return;await Task.Delay(100);}
            throw new TimeoutException("Actual AI desktop probe timed out");
        }
        await core.ExecuteScriptAsync("window.__aiRun('My fictional project is named Luntian. Remember its name. Reply briefly.');");
        await Until(async()=>await core.ExecuteScriptAsync("window.__aiText.includes('event: accepted')") == "true");
        foreach(var mode in new[]{Presentation.Full,Presentation.Widget,Presentation.Hidden,Presentation.Mini})
        {Call("ShowMode",mode);await Task.Delay(100);Check(ReferenceEquals(core,Field<WebView2>("web").CoreWebView2),"same production WebView2 during actual inference: "+mode);}
        await Finish();
        Resources("after-generation");
        Check(await core.ExecuteScriptAsync("window.__aiText.includes('event: completed') && window.__aiText.includes('\"simulated\":false')") == "true","real provider completes across native presentation changes");
        await core.ExecuteScriptAsync("window.__aiRun('What name did I give my fictional project? Reply with its name only.');");await Finish();
        Check(await core.ExecuteScriptAsync("window.__aiText.split('\\n').filter(l=>l.startsWith('data: ')).map(l=>JSON.parse(l.slice(6)).text||'').join('').includes('Luntian') && window.__aiText.includes('event: completed')") == "true","actual multi-turn context survives presentation changes");
        await core.ExecuteScriptAsync("window.__aiRun('How many seats are in the Birch workshop?','knowledge');");await Finish();
        Check(await core.ExecuteScriptAsync("window.__aiText.includes('event: completed') && window.__aiText.includes('\"chunkId\":\"D01-C01\"')") == "true","actual Knowledge stream has server-validated evidence");
        await core.ExecuteScriptAsync("window.__aiRun('Explain binary search in detail.','general',true);");await Finish();
        Check(await core.ExecuteScriptAsync("window.__aiText.includes('event: cancelled')") == "true","actual WebView2 stream cancellation acknowledged");
        await (Task)Call("LockAsync")!;
        await core.ExecuteScriptAsync("fetch('/api/auth/session').then(r=>window.__aiSession=r.status);");
        await Until(async()=>await core.ExecuteScriptAsync("window.__aiSession") == "401");
        Check(true,"native privacy lock revokes real inference session");
        Resources("locked");
        File.WriteAllText(Path.Combine(directory,"ai-evidence-limit.txt"),"Actual isolated production WPF/WebView2 transport, native presentation, inference and lock probe. Synthetic test requests executed in trusted document; not a physical keyboard/mouse assessment or full React composer usability test.");
    }

    private static async Task Security(CoreWebView2 core)
    {
        Call("ShowMode",Presentation.Mini);
        // Capture only the isolated signed-out surface, before any credential is entered.
        foreach(var mode in new[]{Presentation.Mini, Presentation.Full})
        {
            Call("ShowMode", mode);
            await Task.Delay(400);
            await using var image = File.Create(Path.Combine(directory, $"signed-out-{mode}.png"));
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
        }
        Call("ShowMode",Presentation.Mini);
        var password=Environment.GetEnvironmentVariable("Sage__OwnerPassword") ?? throw new InvalidOperationException("Ephemeral API test credential required");
        await core.ExecuteScriptAsync("const input=document.querySelector('#password');Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(input,"+JsonSerializer.Serialize(password)+");input.dispatchEvent(new Event('input',{bubbles:true}));input.form.requestSubmit();");
        await Until(async()=>await core.ExecuteScriptAsync("!!document.querySelector('#draft')")=="true");
        await Until(async()=>await core.ExecuteScriptAsync("!!document.querySelector('.history button')")=="true");
        await Task.Delay(350);
        CaptureOwned("empty");
        var turnWatch=System.Diagnostics.Stopwatch.StartNew();
        await core.ExecuteScriptAsync("const draft=document.querySelector('#draft');Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set.call(draft,'List two short tips for organizing a desk.');draft.dispatchEvent(new Event('input',{bubbles:true}));draft.form.requestSubmit();");
        await Until(async()=>await core.ExecuteScriptAsync("!!document.querySelector('[data-state=running]')")=="true");
        foreach(var mode in new[]{Presentation.Full,Presentation.Widget,Presentation.Hidden,Presentation.Mini})Call("ShowMode",mode);
        await Until(async()=>await core.ExecuteScriptAsync("!!document.querySelector('[data-state=completed]')")=="true");
        Console.WriteLine($"Observed completion in {turnWatch.ElapsedMilliseconds} ms");
        Check(await core.ExecuteScriptAsync("document.querySelectorAll('article').length")== "1","one completed turn after switching all four presentations");
        await Until(async()=>await core.ExecuteScriptAsync("!!document.querySelector('.history button[aria-current]')")=="true");
        await core.ExecuteScriptAsync("document.querySelector('.new').click()");
        await Until(async()=>await core.ExecuteScriptAsync("!document.querySelector('article')")=="true");
        await core.ExecuteScriptAsync("document.querySelector('.history button').click()");
        await Until(async()=>await core.ExecuteScriptAsync("document.querySelector('.prompt')?.textContent==='List two short tips for organizing a desk.' && !!document.querySelector('.copy')")=="true");
        Check(true,"saved turn reopened in WebView2");
        foreach(var mode in new[]{Presentation.Mini,Presentation.Full}){
            Call("ShowMode",mode);await Task.Delay(500);
            CaptureOwned("window-"+mode);
            await using var preview=File.Create(Path.Combine(directory,$"conversation-{mode}.png"));
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,preview);
        }
        await Sample(core,"Full",2500);
        Call("ShowMode",Presentation.Widget);await Task.Delay(200);
        await Sample(core,"Widget",8500);
        var visual=Field<Window>("widget");
        var pixels=new System.Windows.Media.Imaging.RenderTargetBitmap(56,56,96,96,PixelFormats.Pbgra32);
        pixels.Render(visual);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(pixels));
        using(var file=File.Create(Path.Combine(directory,"buddy.png")))png.Save(file);
        Call("ShowMode",Presentation.Mini);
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
        await (Task)Call("LockAsync")!;
        Check(await core.ExecuteScriptAsync("!!document.querySelector('#password') && !document.querySelector('article,aside,#draft') && window.sageLocked && !JSON.stringify(localStorage).includes('List two short tips for organizing a desk.')")=="true","lock removes transcript, draft and sidebar");
        await Task.Delay(250);
        CaptureOwned("locked");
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
