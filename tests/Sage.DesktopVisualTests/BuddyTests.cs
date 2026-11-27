using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using Xunit;

public class BuddyTests
{
    private static void OnSta(Action<Button> verify)
    {
        Exception? failure=null;
        var thread=new Thread(()=>
        {
            try
            {
                using var input=File.OpenRead(Path.Combine(AppContext.BaseDirectory,"Brand.xaml"));
                var resources=(ResourceDictionary)XamlReader.Load(input);
                var buddy=new Button{Style=(Style)resources["BuddyButton"]};
                using var source=new HwndSource(new HwndSourceParameters("Sage offscreen vector test"){ParentWindow=new IntPtr(-3),Width=56,Height=56,WindowStyle=0});
                source.RootVisual=buddy;
                buddy.Measure(new Size(56,56));buddy.Arrange(new Rect(0,0,56,56));buddy.UpdateLayout();verify(buddy);
            }
            catch(Exception e){failure=e;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();Assert.True(thread.Join(TimeSpan.FromSeconds(10)),"WPF render timed out");if(failure!=null)throw new Xunit.Sdk.XunitException(failure.ToString());
    }
    [Fact] public void RenderedBuddyHasTransparentCornersAndVisibleArtwork()=>OnSta(buddy=>
    {
        var bitmap=new RenderTargetBitmap(56,56,96,96,PixelFormats.Pbgra32);bitmap.Render(buddy);
        var pixels=new byte[56*56*4];bitmap.CopyPixels(pixels,56*4,0);
        foreach(var index in new[]{0,55,55*56,56*56-1})Assert.Equal(0,pixels[index*4+3]);
        var visible=Enumerable.Range(0,56*56).Count(i=>pixels[i*4+3]>0);Assert.InRange(visible,300,2500);
    });
    [Fact] public void TransparentCornersDoNotCaptureClicks()=>OnSta(buddy=>
    {
        Assert.Null(buddy.InputHitTest(new Point(0,0)));Assert.Null(buddy.InputHitTest(new Point(55,55)));Assert.NotNull(buddy.InputHitTest(new Point(28,28)));
    });
}
