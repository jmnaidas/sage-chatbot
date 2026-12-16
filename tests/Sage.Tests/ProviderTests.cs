using System.Text;
using Microsoft.Extensions.Configuration;
using Sage.Api;
using Xunit;

public class ProviderTests
{
    [Theory]
    [InlineData("[]")]
    [InlineData("{\"message\":null}")]
    [InlineData("{\"message\":{\"content\":42}}")]
    [InlineData("{\"done\":\"true\"}")]
    public async Task InvalidFrameSchemaFailsExplicitly(string frame)
    {
        using var provider=new OllamaProvider(new("ollama","gemma3:4b",""),new InvalidFrame(frame));
        var failure=await Assert.ThrowsAsync<ProviderFailure>(async()=>{await foreach(var text in provider.Generate([new("user","q")],default)){} });
        Assert.Equal("invalid_provider_frame",failure.Code);
    }
    private sealed class InvalidFrame(string frame) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
            =>Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(frame+"\n")});
    }
    [Fact] public async Task SplitReasoningTagIsNeverEmitted()
    {
        using var provider=new OllamaProvider(new("ollama","gemma3:4b",""),new Frames());
        var output=new StringBuilder();
        var error=await Assert.ThrowsAsync<ProviderFailure>(async()=>{await foreach(var text in provider.Generate([new("user","question")],default))output.Append(text);});
        Assert.Equal("unexpected_reasoning_output",error.Code);Assert.Equal("",output.ToString());
    }
    private sealed class Frames : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
            =>Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("{\"message\":{\"content\":\"<thi\"}}\n{\"message\":{\"content\":\"nk>secret\"},\"done\":true}\n")});
    }
    [Fact] public async Task ImplicitQwenReasoningIsDiscardedAcrossFrames()
    {
        using var provider=new OllamaProvider(new("ollama","qwen3:4b",""),new QwenFrames());
        var output=new StringBuilder();await foreach(var text in provider.Generate([new("user","question")],default))output.Append(text);
        Assert.Equal("Answer",output.ToString());
    }
    private sealed class QwenFrames : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
            =>Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("{\"message\":{\"content\":\"private reasoning</thi\"}}\n{\"message\":{\"content\":\"nk>Answer\"},\"done\":true}\n")});
    }
    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://localhost:11434")]
    [InlineData("http://127.0.0.1:11434@evil.example")]
    [InlineData("http://127.0.0.1:11434/other")]
    public void EndpointCannotBeRedirected(string endpoint)
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Sage:Ai:Endpoint"]=endpoint}).Build();
        Assert.Throws<InvalidOperationException>(()=>AiSettings.Read(config));
    }
    [Fact] public void RealProviderRequiresExplicitApprovedModel()
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Sage:Ai:Provider"]="ollama"}).Build();
        Assert.Throws<InvalidOperationException>(()=>AiSettings.Read(config));
    }
    [Fact] public async Task UnicodeFramesRemainIntact()
    {
        using var stream=new MemoryStream(Encoding.UTF8.GetBytes("{\"text\":\"Kumusta 🌱\"}\r\n{\"done\":true}\n"));
        var lines=new List<string>();await foreach(var line in OllamaProvider.Lines(stream,default))lines.Add(line);
        Assert.Equal(2,lines.Count);Assert.Contains("🌱",lines[0]);Assert.DoesNotContain('\r',lines[0]);
    }
    [Fact] public async Task OversizedFrameFailsClosed()
    {
        using var stream=new MemoryStream(new byte[65537]);
        var failure=await Assert.ThrowsAsync<ProviderFailure>(async()=>{await foreach(var line in OllamaProvider.Lines(stream,default)){} });
        Assert.Equal("provider_frame_limit",failure.Code);
    }
    [Fact] public async Task CancelledReadStops()
    {
        using var stop=new CancellationTokenSource();stop.Cancel();using var stream=new MemoryStream([1,2,3]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async()=>{await foreach(var line in OllamaProvider.Lines(stream,stop.Token)){} });
    }
}
