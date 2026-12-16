using Sage.Desktop;
using Sage.Api;
using Xunit;

public class Batch3Tests
{
    [Theory]
    [InlineData(1,0,0,1920,1040)]
    [InlineData(1.5,-2560,0,2560,1370)]
    [InlineData(2,80,0,1200,900)]
    public void RemovedDisplayFallsInsideRemainingWorkArea(double scale,int x,int y,int w,int h)
    {
        var area=new Bounds(x,y,w,h);
        foreach(var size in new[]{(56,56),(420,600),(1180,800)}){
            var result=Bounds.Clamp(new Bounds(9000,-9000,size.Item1*scale,size.Item2*scale),area);
            Assert.InRange(result.X,x,x+w-result.Width);
            Assert.InRange(result.Y,y,y+h-result.Height);
            Assert.Equal(result,Bounds.Clamp(result,area));
        }
    }
    [Theory]
    [InlineData("Translate from English to Filipino: Good evening.","Filipino")]
    [InlineData("Translate from Filipino to English: Salamat.","English")]
    [InlineData("Answer in Taglish. What is a queue?","Taglish")]
    public void MostRecentTargetWins(string prompt,string language)=>Assert.Equal(language,AnswerPolicy.Language(prompt,[new("user","Use English")]));
    [Fact]
    public void TranslationIsNotARequestToBrowse()=>Assert.False(AnswerPolicy.RequiresLiveData("Translate into Filipino: What is the weather today?"));
}
