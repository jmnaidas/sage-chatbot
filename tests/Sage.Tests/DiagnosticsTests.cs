using Sage.Desktop;
using Xunit;

public class DiagnosticsTests
{
    [Fact]
    public void LocalDiagnosticBoundaries()
    {
        var start=DateTime.UtcNow;
        Assert.False(DiagnosticLog.Rotate(start,start.AddDays(6),25*1024*1024));
        Assert.True(DiagnosticLog.Rotate(start,start.AddDays(7),1));
        Assert.True(DiagnosticLog.Rotate(start,start,25*1024*1024+1));
        Assert.True(DiagnosticLog.Rotate(start,start.AddHours(-1),1));
    }
}
