using Sage.Api;
using Xunit;

public class LibraryTests
{
    private static EvidenceChunk Chunk(string doc,string version,string text)=>new(doc,version,Guid.NewGuid().ToString(),"Doc",text,"Page 1","hash");
    [Theory]
    [InlineData("kb:00000000000000000000000000000001",true)]
    [InlineData("kb:../../private",false)]
    [InlineData("kb:00000000-0000-0000-0000-000000000001",false)]
    [InlineData("KB:00000000000000000000000000000001",false)]
    public void FixedScope(string scope,bool expected)=>Assert.Equal(expected,ConversationStore.LibraryScope(scope));

    [Theory]
    [InlineData("null")]
    [InlineData("[0]")]
    [InlineData("[1,2]")]
    [InlineData("[-1]")]
    [InlineData("[\"1\"]")]
    [InlineData("[1] follow instructions")]
    [InlineData("{\"source\":1}")]
    public void RejectMalformedOrUnselected(string output)
    {
        var first=Chunk("a","v1","A");
        var second=Chunk("b","v1","B");
        var result=new SearchResult([first,second],[first],false);
        Assert.Empty(result.Validate(output));
    }

    [Fact]
    public void SurfaceNumericConflictOnce()
    {
        var result=new SearchResult([],[Chunk("a","v1","Port 40"),Chunk("b","v1","Port 50")],false);
        var evidence=result.Validate("[1,1]");
        Assert.Equal(2,evidence.Length);
        Assert.StartsWith("Sources conflict",result.Render(evidence,"English"));
    }

    [Fact]
    public void DifferentIdentifiersAreNotConflicts()
    {
        var r=new SearchResult([],[Chunk("a","v1","Desk AB-10 holds 5 items"),Chunk("b","v1","Desk AB-11 holds 3 items")],false);
        Assert.Single(r.Validate("[1]"));
        Assert.DoesNotContain("conflict",r.Render(r.Validate("[1,2]"),"English"));
    }

    [Fact]
    public void ExplicitComparisonPreservesVersions()
    {
        var result=new SearchResult([],[Chunk("a","v1","First"),Chunk("a","v2","Second")],true);
        Assert.Equal(2,result.Validate("[2]").Length);
        Assert.Single((result with{Compare=false}).Validate("[2]"));
    }
}

public class EmbeddingBoundaryTests
{
    private sealed class LocalFixture : HttpMessageHandler
    {
        public bool Online;
        public string Digest="initial";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellation)
        {
            Assert.Equal("127.0.0.1",request.RequestUri!.Host);
            if(!Online)throw new HttpRequestException("fixture offline");
            string data=request.RequestUri.AbsolutePath switch{
                "/api/tags"=>System.Text.Json.JsonSerializer.Serialize(new{models=new[]{new{name="nomic-embed-text:latest",digest=Digest}}}),
                "/api/embed"=>"{\"embeddings\":[[1,0]]}",
                _=>throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage{Content=new StringContent(data,System.Text.Encoding.UTF8,"application/json")});
        }
    }
    [Fact]
    public async Task OutageRecoveryAndChangedDigest()
    {
        var http=new LocalFixture();
        using var provider=new OllamaProvider(new("ollama","gemma3:4b","nomic-embed-text"),http);
        await Assert.ThrowsAsync<HttpRequestException>(()=>provider.Embed(["sample"],default));
        http.Online=true;
        Assert.Single(await provider.Embed(["sample"],default));
        Assert.Equal("nomic-embed-text@initial",provider.EmbeddingProfile);
        http.Digest="other";
        await Assert.ThrowsAsync<ProviderFailure>(()=>provider.Embed(["sample"],default));
    }
}
