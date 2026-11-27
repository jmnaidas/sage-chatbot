using Sage.Desktop;
using Xunit;

public sealed class RecoveryTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "Sage-Recovery-" + Guid.NewGuid().ToString("N"));
    public RecoveryTests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, true);

    [Fact] public void SavedPositionSurvivesNewPreferencesInstance()
    {
        var before = Preferences.Load(directory);
        before.Windows["Widget"] = new Bounds(312, 247, 56, 56);
        before.MiniTopmost = true;
        before.Save();
        var after = Preferences.Load(directory);
        Assert.Equal(before.Windows["Widget"], after.Windows["Widget"]);
        Assert.True(after.MiniTopmost);
        Assert.False(File.Exists(Path.Combine(directory, "windows.json.tmp")));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"Windows\":null}")]
    [InlineData("{\"Windows\":{\"Widget\":{\"X\":0,\"Y\":0,\"Width\":-1,\"Height\":56}}}")]
    [InlineData("{\"Windows\":{\"Unexpected\":{\"X\":0,\"Y\":0,\"Width\":56,\"Height\":56}}}")]
    public void CorruptOrInvalidPreferencesRecover(string json)
    {
        File.WriteAllText(Path.Combine(directory, "windows.json"), json);
        var prefs = Preferences.Load(directory);
        Assert.Empty(prefs.Windows);
        prefs.Save();
        Assert.Empty(Preferences.Load(directory).Windows);
    }

    [Theory]
    [InlineData(1.0)] [InlineData(1.25)] [InlineData(1.5)] [InlineData(2.0)]
    public void SimulatedDisconnectedMonitorClampsScaledWidget(double scale)
    {
        var area = new Bounds(0, 0, 1920, 1040);
        var result = Bounds.Clamp(new Bounds(-1800, 1200, 56 * scale, 56 * scale), area);
        Assert.Equal(0, result.X);
        Assert.Equal(area.Height - 56 * scale, result.Y);
        Assert.Equal(56 * scale, result.Width);
    }

    [Fact] public void SimulatedChangedWorkAreaKeepsEntireWindowVisible()
    {
        var area = new Bounds(-2560, 80, 2560, 1320);
        var result = Bounds.Clamp(new Bounds(-100, -20, 1180, 800), area);
        Assert.Equal(new Bounds(-1180, 80, 1180, 800), result);
    }
}
