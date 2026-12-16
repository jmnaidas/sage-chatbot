using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Data;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Sage.Desktop;

public sealed class App : Application
{
    private readonly PresentationState state = new();
    private readonly Preferences prefs;
    public App() : this(Preferences.DataPath) { }
    internal App(string dataDirectory) { prefs = Preferences.Load(dataDirectory); }
    private readonly SingleInstance instance = new();
    private Window widget = null!, content = null!;
    private WebView2 web = null!;
    private Forms.NotifyIcon tray = null!;
    private TextBlock banner = null!;
    private bool exiting, initialized, moving, transitioning, nativeLocked = true;
    private GlobalHotkey hotkey = null!;
    private Button pinButton = null!, expandButton = null!;
    private System.Drawing.Icon trayIcon = null!;
    private bool reducedMotion;
    private string buddyState="locked";
    private void UpdateBuddy()
    {
        var symbol=(Button)widget.Content;
        symbol.Opacity=buddyState=="locked"?.78:1;
        System.Windows.Automation.AutomationProperties.SetName(symbol,"Open Sage · "+buddyState);
        if(symbol.Template?.FindName("signal",symbol) is System.Windows.Shapes.Ellipse ring){
            ring.BeginAnimation(UIElement.OpacityProperty,null);
            ring.Stroke=buddyState switch{
                "error"=>Brushes.Coral,"cancelling"=>Brushes.Goldenrod,"generating"=>Brushes.SpringGreen,
                "thinking"=>Brushes.Turquoise,_=>Brushes.Transparent};
            if(!reducedMotion && widget.IsVisible && SystemParameters.ClientAreaAnimation && buddyState is "thinking" or "generating"){
                var pulse=new DoubleAnimation(.3,1,TimeSpan.FromSeconds(buddyState=="thinking"?.7:1.2)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
                Timeline.SetDesiredFrameRate(pulse,10);
                ring.BeginAnimation(UIElement.OpacityProperty,pulse);
            }
        }
    }
    private Point down;
    private long transitionCount;
    [STAThread] public static void Main() => new App().Run();
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e); ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var exitLocked = e.Args is ["--exit-locked"];
        if (!instance.IsPrimary || exitLocked) {
            if (!instance.IsPrimary) await instance.SignalAsync(exitLocked ? (byte)2 : (byte)1);
            instance.Dispose(); Shutdown(); return;
        }
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Sage.Desktop;component/Assets/Brand.xaml", UriKind.Relative) });
        BuildWindows(); BuildTray();
        hotkey = new GlobalHotkey(() => ShowMode(Presentation.Mini), prefs.StorageDirectory);
        if (hotkey.Selection.Active == null || hotkey.Selection.Attempts.Count > 1)
        {
            banner.Text = hotkey.Description;
            tray.ShowBalloonTip(8000, "Sage shortcut", hotkey.Description, Forms.ToolTipIcon.Warning);
        }
        _ = instance.ListenAsync(() => Dispatcher.InvokeAsync(() => ShowMode(Presentation.Mini)),
            () => Dispatcher.InvokeAsync(ExitIfLockedAsync));
        SystemEvents.DisplaySettingsChanged += DisplayChanged;
        SystemEvents.SessionSwitch += SessionSwitch;
        var managed = Environment.GetEnvironmentVariable("SAGE_LAUNCHER_PIPE") == "1" && Console.IsInputRedirected;
        ShowMode(managed ? Presentation.Mini : Presentation.Widget);
        if (managed) _ = WatchLauncherAsync();
        await InitializeWeb();
    }

    private async Task WatchLauncherAsync()
    {
        try { await Task.Run(Console.ReadLine); } catch (IOException) { }
        await ExitAsync();
    }

    private async Task<bool> LoginVisibleAsync()
    {
        if (!initialized || exiting || !web.IsVisible) return false;
        try {
            return await web.ExecuteScriptAsync("window.sageLocked === true && !!document.querySelector('input#password[type=password]')?.getClientRects().length") == "true";
        } catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { return false; }
    }

    private async Task ExitIfLockedAsync()
    {
        if (await LoginVisibleAsync()) await ExitAsync();
    }

    private async Task LockOnStartupAsync()
    {
        await LockAsync();
        if (Environment.GetEnvironmentVariable("SAGE_LAUNCHER_PIPE") != "1" || !Console.IsOutputRedirected) return;
        for (var i = 0; i < 50 && !exiting; i++) {
            if (await LoginVisibleAsync()) { Console.WriteLine("SAGE_LOGIN_READY"); return; }
            await Task.Delay(100);
        }
    }
    private Button IconButton(string label, string geometry, Action click)
    {
        var b = new Button { Content = Icon(geometry), Style = (Style)FindResource("HeaderButton"), ToolTip = label };
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_,_) => click(); return b;
    }
    private static System.Windows.Shapes.Path Icon(string geometry) => new() { Data = Geometry.Parse(geometry), Stroke = new SolidColorBrush(Color.FromRgb(22,72,62)), StrokeThickness = 1.6, Width = 18, Height = 18, Stretch = Stretch.Uniform, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    private const string ExpandIcon = "M2,8 V2 H8 M16,2 H22 V8 M22,16 V22 H16 M8,22 H2 V16";
    private const string RestoreIcon = "M3,9 H15 V21 H3 Z M9,9 V3 H21 V15 H15";
    private void BuildWindows()
    {
        widget = new Window { Title = "Sage widget", Width = 56, Height = 56, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize, ShowActivated = false };
        var symbol = new Button { Style = (Style)FindResource("BuddyButton"), ToolTip = "Open Sage · arrow keys move Buddy · shortcut details in tray" };
        System.Windows.Automation.AutomationProperties.SetName(symbol, "Open Sage");
        symbol.PreviewMouseLeftButtonDown += (_, e) => { down = e.GetPosition(widget); moving = false; };
        symbol.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed && !moving && (e.GetPosition(widget)-down).Length > 5)
            { moving = true; symbol.Opacity=.8; try { widget.DragMove(); } catch (InvalidOperationException) { } finally { symbol.Opacity=1; } Fit(widget); SaveBounds(); }
        };
        symbol.Click += (_,_) => { if (!moving) ShowMode(Presentation.Mini); moving = false; };
        symbol.PreviewKeyDown += (_, e) =>
        {
            var b = Native.Read(widget); var offset = e.Key switch { Key.Left => (-10,0), Key.Right => (10,0), Key.Up => (0,-10), Key.Down => (0,10), _ => (0,0) };
            if (offset != (0,0)) { Native.Place(widget, b with { X = b.X + offset.Item1, Y = b.Y + offset.Item2 }); SaveBounds(); e.Handled = true; }
        };
        widget.Content = symbol;
        var idle = new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromSeconds(6) };
        idle.Tick += async (_,_) => {
            if (reducedMotion || buddyState=="locked" || !SystemParameters.ClientAreaAnimation || symbol.IsMouseOver || moving) return;
            var eyes=(UIElement)symbol.Template.FindName("blink",symbol);
            var body=(UIElement)symbol.Template.FindName("body",symbol);
            var shift=new TranslateTransform();
            body.RenderTransform=shift;
            var breath=new DoubleAnimation(0,-1.6,TimeSpan.FromSeconds(.85)){
                AutoReverse=true, FillBehavior=FillBehavior.Stop, AccelerationRatio=.4,DecelerationRatio=.4
            };
            Timeline.SetDesiredFrameRate(breath,12);
            shift.BeginAnimation(TranslateTransform.YProperty,breath);
            eyes.Visibility=Visibility.Visible;
            await Task.Delay(115);
            eyes.Visibility=Visibility.Hidden;
        };
        symbol.Loaded+=(_,_)=>UpdateBuddy();
        widget.IsVisibleChanged += (_,_) => { idle.IsEnabled=widget.IsVisible; UpdateBuddy(); };
        widget.SourceInitialized += (_,_) =>
        {
            HwndSource.FromHwnd(new WindowInteropHelper(widget).Handle).AddHook(Hook);
        };
        content = new Window { Title = "Sage — Your Personal AI Desktop Companion", Width = 420, Height = 600, MinWidth = 360, MinHeight = 440, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.CanResize, Background = new SolidColorBrush(Color.FromRgb(245,245,239)), Icon = (ImageSource)FindResource("ChatEmblem") };
        WindowChrome.SetWindowChrome(content, new WindowChrome { CaptionHeight = 48, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(8), UseAeroCaptionButtons = false });
        var root = new DockPanel { Margin = new Thickness(6) };
        var header = new DockPanel { Height = 44, LastChildFill = true }; DockPanel.SetDock(header, Dock.Top);
        var controls = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(controls, Dock.Right);
        pinButton = IconButton("Pin window", "M8,2 H16 M9,2 V8 L5,13 V15 H19 V13 L15,8 V2 M12,15 V22", ToggleTopmost);
        expandButton = IconButton("Expand to Full", ExpandIcon, () => ShowMode(state.Current == Presentation.Full ? Presentation.Mini : Presentation.Full));
        controls.Children.Add(pinButton); controls.Children.Add(expandButton);
        controls.Children.Add(IconButton("Collapse to Buddy", "M3,4 H21 V18 H3 Z M8,22 H16 M8,9 L12,13 16,9", () => ShowMode(Presentation.Widget)));
        controls.Children.Add(IconButton("More actions", "M3,12 H5 M11,12 H13 M19,12 H21", () => { var p = content.PointToScreen(new Point(Math.Max(8,content.ActualWidth-210),48)); tray.ContextMenuStrip!.Show((int)p.X,(int)p.Y); }));
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10,0,4,0), VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Image { Source = (ImageSource)FindResource("ChatEmblem"), Width = 25, Height = 25, Margin = new Thickness(0,0,8,0) });
        brand.Children.Add(new TextBlock { Text = "sage.", FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(13,36,33)) });
        header.Children.Add(controls); header.Children.Add(brand);
        banner = new TextBlock { Text = "", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8,3,8,3), Foreground = new SolidColorBrush(Color.FromRgb(124,53,36)) };
        var bannerStyle = new Style(typeof(TextBlock)); var empty = new DataTrigger { Binding = new Binding("Text") { RelativeSource = new RelativeSource(RelativeSourceMode.Self) }, Value = "" }; empty.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed)); bannerStyle.Triggers.Add(empty); banner.Style = bannerStyle;
        DockPanel.SetDock(banner, Dock.Top);
        web = new WebView2(); root.Children.Add(header); root.Children.Add(banner); root.Children.Add(web); content.Content = root;
        content.Closing += (_,e) => { if (!exiting) { e.Cancel = true; ShowMode(Presentation.Hidden); } };
        content.SourceInitialized += (_,_) => HwndSource.FromHwnd(new WindowInteropHelper(content).Handle).AddHook(Hook);
        content.LocationChanged += (_,_) => { if (content.IsVisible && content.WindowState == WindowState.Normal) SaveBounds(); };
        content.SizeChanged += (_,_) => { if (content.IsVisible && content.WindowState == WindowState.Normal) SaveBounds(); };
        new WindowInteropHelper(content).EnsureHandle();
    }
    private void BuildTray()
    {
        using (var iconStream = GetResourceStream(new Uri("pack://application:,,,/Sage.Desktop;component/Assets/sage.ico")).Stream) trayIcon = new System.Drawing.Icon(iconStream);
        tray = new Forms.NotifyIcon { Text = "Sage — Just ask Sage", Icon = trayIcon, Visible = true };
        var menu = new Forms.ContextMenuStrip();
        void Add(string title, Action action) => menu.Items.Add(title, null, (_,_) => Dispatcher.Invoke(action));
        Add("Open Sage", () => ShowMode(state.LastContent)); Add("Show widget", () => ShowMode(Presentation.Widget)); Add("Hide Sage", () => ShowMode(Presentation.Hidden));
        Add("Reset window position", Reset); Add("Lock", () => _ = LockAsync()); Add("Exit", () => _ = ExitAsync());
        menu.Items.Insert(0, new Forms.ToolStripMenuItem("Shortcut information", null, (_,_) => Dispatcher.Invoke(() => MessageBox.Show(content, hotkey.Description + "\n\nConfigure SAGE_HOTKEY before launching Sage. Closing hides to tray; Exit ends the desktop.", "Sage shortcut"))));
        widget.MouseRightButtonUp += (_,_) => menu.Show(Forms.Cursor.Position);
        tray.ContextMenuStrip = menu; tray.DoubleClick += (_,_) => Dispatcher.Invoke(() => ShowMode(Presentation.Mini));
    }
    private async Task InitializeWeb()
    {
        try
        {
            Directory.CreateDirectory(prefs.StorageDirectory);
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(prefs.StorageDirectory, "WebView2"));
            await web.EnsureCoreWebView2Async(env);
            var core = web.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false; core.Settings.AreDevToolsEnabled = false; core.Settings.AreDefaultContextMenusEnabled = false; core.Settings.IsStatusBarEnabled = false; core.Settings.IsPasswordAutosaveEnabled = false; core.Settings.IsGeneralAutofillEnabled = false;
            // Cancelled navigation can still race network dispatch in the runtime.
            // Enforce the same origin at the request boundary, before any response loads.
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += (_,e) =>
            {
                if (!BridgeRules.Trusted(e.Request.Uri))
                    e.Response = core.Environment.CreateWebResourceResponse(Stream.Null, 403, "Forbidden", "Content-Type: text/plain");
            };
            core.NavigationStarting += (_,e) => { if (!BridgeRules.Trusted(e.Uri)) { e.Cancel = true; banner.Text = "Blocked navigation outside Sage."; } };
            core.FrameNavigationStarting += (_,e) => e.Cancel = true;
            core.NewWindowRequested += (_,e) => { e.Handled = true; banner.Text = "External windows are disabled in M1A."; };
            core.PermissionRequested += (_,e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_,e) => e.Cancel = true;
            core.ServerCertificateErrorDetected += (_,e) => { e.Action = CoreWebView2ServerCertificateErrorAction.Cancel; banner.Text = "HTTPS certificate is not trusted. See docs/setup.md; no TLS bypass is enabled."; };
            core.WebMessageReceived += (_,e) => ReceiveNativeMessage(e.WebMessageAsJson, e.Source);
            core.NavigationCompleted += (_,e) => { if (!e.IsSuccess) banner.Text = "Local Sage could not load. Start the API and check trusted HTTPS."; };
            initialized = true; core.Navigate(BridgeRules.Origin + "/");
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException or IOException)
        { banner.Text = "WebView2 could not initialize. Verify the WebView2 runtime and local data directory."; ShowMode(Presentation.Mini); }
    }
    private void ReceiveNativeMessage(string json, string source)
    {
        var command = BridgeRules.Parse(json, source);
        switch (command)
        {
            case string s when s.StartsWith("buddy-",StringComparison.Ordinal): buddyState=s[6..]; UpdateBuddy(); break;
            case "motion-off": case "motion-auto": reducedMotion=command=="motion-off"; UpdateBuddy(); break;
            case "ready": SendPresentation(); if (nativeLocked) _ = LockOnStartupAsync(); break;
            case "mini": ShowMode(Presentation.Mini); break;
            case "full": ShowMode(Presentation.Full); break;
            case "widget": ShowMode(Presentation.Widget); break;
            case "topmost": ToggleTopmost(); break;
            case "reset": Reset(); break;
            case "lock": _ = LockAsync(); break;
            default: banner.Text = "Rejected invalid native message."; break;
        }
    }
    private void ShowMode(Presentation next)
    {
        var watch = Stopwatch.StartNew(); SaveBounds();
        var focusWidget = next == Presentation.Widget && state.Current != Presentation.Widget;
        transitioning = true;
        state.Change(next);
        if (initialized)
        {
            try
            {
                web.CoreWebView2.MemoryUsageTargetLevel = next is Presentation.Hidden or Presentation.Widget
                    ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
            }
            catch (NotImplementedException) { /* Older WebView2 runtime retains its own targets. */ }
            catch (System.Runtime.InteropServices.COMException) { /* Optional memory hint only. */ }
        }
        if (next is Presentation.Mini or Presentation.Full)
        {
            widget.Hide(); content.WindowState = WindowState.Normal;
            content.Topmost = next == Presentation.Mini && prefs.MiniTopmost;
            UpdatePin();
            expandButton.Content = Icon(next == Presentation.Mini ? ExpandIcon : RestoreIcon);
            expandButton.ToolTip = next == Presentation.Mini ? "Expand to Full" : "Restore Mini";
            System.Windows.Automation.AutomationProperties.SetName(expandButton, (string)expandButton.ToolTip);
            content.Show(); RestoreBounds(content, next.ToString(), next == Presentation.Mini ? 420 : 1180, next == Presentation.Mini ? 600 : 800);
            content.Activate(); web.Focus(); SendPresentation();
        }
        else
        {
            content.Hide();
            if (next == Presentation.Widget)
            {
                widget.Show(); RestoreBounds(widget, "Widget", 56, 56);
                if (focusWidget) { widget.Activate(); ((Button)widget.Content).Focus(); }
            }
            else widget.Hide();
        }
        transitioning = false; SaveBounds(); watch.Stop(); transitionCount++;
        try { Directory.CreateDirectory(prefs.StorageDirectory); DiagnosticLog.Append(Path.Combine(prefs.StorageDirectory, "transitions.jsonl"), JsonSerializer.Serialize(new { sample = transitionCount, mode = next.ToString(), dispatchMs = watch.Elapsed.TotalMilliseconds, utc = DateTimeOffset.UtcNow }) + Environment.NewLine); } catch (IOException) { }
    }
    private void SendPresentation() { if (initialized) web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { version = 1, type = "presentation", mode = state.Current.ToString().ToLowerInvariant(), topmost = content.Topmost })); }
    private void ToggleTopmost() { content.Topmost = !content.Topmost; if (state.Current == Presentation.Mini) { prefs.MiniTopmost = content.Topmost; prefs.Save(); } UpdatePin(); SendPresentation(); }
    private void UpdatePin() { pinButton.Background = content.Topmost ? new SolidColorBrush(Color.FromRgb(141,245,209)) : Brushes.Transparent; pinButton.ToolTip = content.Topmost ? "Unpin window" : "Pin window"; System.Windows.Automation.AutomationProperties.SetName(pinButton, (string)pinButton.ToolTip); }
    private async Task LockAsync()
    {
        nativeLocked = true; web.Visibility = Visibility.Hidden;
        if (!initialized) return;
        try
        {
            // Fixed script, no user interpolation. Revocation is done by the shared authenticated API.
            var result = await web.ExecuteScriptAsync("window.sageLock ? window.sageLock() : false");
            // ExecuteScriptAsync does not await promises; wait via a separate fixed completion probe.
            for (var i = 0; i < 40; i++) { await Task.Delay(100); if (await web.ExecuteScriptAsync("window.sageLocked === true") == "true") { web.Visibility = Visibility.Visible; nativeLocked = false; return; } }
            banner.Text = "Sage is concealed. Session revocation could not be confirmed; restore the API and lock again.";
        }
        catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException) { banner.Text = "Sage is concealed until secure lock completes."; }
    }
    private async Task ExitAsync()
    {
        if (exiting) return; exiting = true; SaveBounds(); await LockAsync();
        hotkey.Dispose(); SystemEvents.DisplaySettingsChanged -= DisplayChanged; SystemEvents.SessionSwitch -= SessionSwitch;
        tray.Visible = false; tray.Dispose(); trayIcon.Dispose(); web.Dispose(); instance.Dispose(); content.Close(); widget.Close(); Shutdown();
    }
    private void RestoreBounds(Window w, string key, double width, double height)
    {
        var desired = prefs.Windows.TryGetValue(key, out var b) && b.Valid ? b : new Bounds(24,24,width,height);
        var (area, scale) = Native.Work(desired);
        if (!prefs.Windows.ContainsKey(key)) desired = new Bounds(area.X+24,area.Y+24,width*scale,height*scale);
        if (key == "Widget") desired = desired with { Width = 56*scale, Height = 56*scale };
        Native.Place(w, desired);
    }
    private void SaveBounds()
    {
        if (transitioning) return;
        if (widget != null && widget.IsVisible) prefs.Windows["Widget"] = Native.Read(widget);
        if (content != null && content.IsVisible && content.WindowState == WindowState.Normal && state.Current is Presentation.Mini or Presentation.Full) prefs.Windows[state.Current.ToString()] = Native.Read(content);
        prefs.Save();
    }
    private void Fit(Window window) { if (window.IsVisible && window.WindowState == WindowState.Normal) Native.Place(window, Native.Read(window)); }
    private void Reset() { prefs.Windows.Clear(); prefs.Save(); transitioning = true; ShowMode(state.Current == Presentation.Hidden ? Presentation.Widget : state.Current); }
    private void DisplayChanged(object? s, EventArgs e) => Dispatcher.BeginInvoke(() => { Fit(widget); Fit(content); SaveBounds(); });
    private void SessionSwitch(object s, SessionSwitchEventArgs e) { if (e.Reason == SessionSwitchReason.SessionLock) Dispatcher.BeginInvoke(() => _ = LockAsync()); }
    private IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x0024) { Native.ConstrainMaximizedBounds(h, l); handled = true; }
        if (msg == 0x0232) Dispatcher.BeginInvoke(() => { Fit(widget); Fit(content); SaveBounds(); });
        if (msg == 0x02E0) Dispatcher.BeginInvoke(() => { Fit(widget); Fit(content); });
        return IntPtr.Zero;
    }
}
