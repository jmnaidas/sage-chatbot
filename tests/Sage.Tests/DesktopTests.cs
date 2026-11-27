using Sage.Desktop;
using Xunit;
public class DesktopTests
{
    [Fact] public void HiddenRestoresLastContent() { var s = new PresentationState(); s.Change(Presentation.Full); s.Change(Presentation.Hidden); s.Restore(); Assert.Equal(Presentation.Full, s.Current); }
    [Fact] public void WidgetDoesNotForgetMini() { var s = new PresentationState(); s.Change(Presentation.Mini); s.Change(Presentation.Widget); s.Restore(); Assert.Equal(Presentation.Mini, s.Current); }
    [Fact] public void ClampSupportsNegativeMonitor() => Assert.Equal(new Bounds(-1920,0,420,600), Bounds.Clamp(new Bounds(-3000,-10,420,600), new Bounds(-1920,0,1920,1080)));
    [Fact] public void OversizedWindowFitsWorkArea() => Assert.Equal(new Bounds(0,0,800,600), Bounds.Clamp(new Bounds(900,900,1200,800), new Bounds(0,0,800,600)));
    [Fact] public void CorruptCoordinatesRecover() => Assert.Equal(new Bounds(24,24,420,600), Bounds.Clamp(new Bounds(double.NaN,0,10,10), new Bounds(0,0,1920,1080)));
    [Theory][InlineData("mini")][InlineData("full")][InlineData("widget")][InlineData("lock")][InlineData("reset")][InlineData("topmost")][InlineData("ready")]
    public void AllowedCommands(string command) => Assert.Equal(command, BridgeRules.Parse($"{{\"version\":1,\"command\":\"{command}\"}}", BridgeRules.Origin));
    [Theory][InlineData("{")][InlineData("[]")][InlineData("{\"version\":2,\"command\":\"mini\"}")][InlineData("{\"version\":1,\"command\":\"exec\"}")][InlineData("{\"version\":1,\"command\":\"mini\",\"path\":\"x\"}")][InlineData("{\"version\":1,\"command\":false}")]
    public void RejectsBadSchema(string json) => Assert.Null(BridgeRules.Parse(json, BridgeRules.Origin));
    [Theory][InlineData("http://localhost:7243")][InlineData("https://localhost:7244")][InlineData("https://localhost.evil:7243")][InlineData("https://evil@localhost:7243")][InlineData("file:///test")]
    public void RejectsUntrustedOrigin(string origin) => Assert.Null(BridgeRules.Parse("{\"version\":1,\"command\":\"mini\"}", origin));
}
