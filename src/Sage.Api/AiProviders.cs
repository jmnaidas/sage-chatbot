using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Sage.Api;

public sealed record AiMessage(string Role, string Content){public bool PassageSelection {get;init;}}
public sealed record AiSettings(string Provider, string GenerationModel, string EmbeddingModel)
{
    public static readonly Uri Endpoint = new("http://127.0.0.1:11434/");
    public static AiSettings Read(IConfiguration configuration)
    {
        var provider=configuration["Sage:Ai:Provider"] ?? "deterministic";
        var generation=configuration["Sage:Ai:GenerationModel"] ?? "";
        var embedding=configuration["Sage:Ai:EmbeddingModel"] ?? "";
        var endpoint=configuration["Sage:Ai:Endpoint"];
        if(endpoint!=null && endpoint!=Endpoint.AbsoluteUri.TrimEnd('/') && endpoint!=Endpoint.AbsoluteUri)
            throw new InvalidOperationException("Only the fixed loopback Ollama endpoint is permitted.");
        if(provider is not ("deterministic" or "ollama")) throw new InvalidOperationException("Invalid AI provider.");
        if(provider=="ollama" && generation is not ("qwen3:4b" or "gemma3:4b")) throw new InvalidOperationException("Explicit approved generation model required.");
        if(embedding!="" && embedding is not ("nomic-embed-text" or "qwen3-embedding:0.6b")) throw new InvalidOperationException("Invalid embedding model.");
        return new(provider,generation,embedding);
    }
}

public interface IGenerationProvider
{
    IAsyncEnumerable<string> Generate(IReadOnlyList<AiMessage> messages,CancellationToken cancellation);
}
public interface IEmbeddingProvider
{
    Task<float[][]> Embed(string[] texts,CancellationToken cancellation,bool query=false);
}
public sealed class ProviderFailure(string code) : Exception(code)
{
    public string Code { get; }=code;
}

public sealed class DeterministicProvider : IGenerationProvider
{
    public async IAsyncEnumerable<string> Generate(IReadOnlyList<AiMessage> messages,[EnumeratorCancellation] CancellationToken cancellation)
    {
        foreach(var word in "This is a deterministic simulated response. No AI inference is performed in simulation mode.".Split(' '))
        { cancellation.ThrowIfCancellationRequested(); yield return word+" "; await Task.Delay(20,cancellation); }
    }
}

public sealed class OllamaProvider : IGenerationProvider,IEmbeddingProvider,IDisposable
{
    private readonly AiSettings settings;
    private readonly HttpClient client;
    private string? embeddingDigest;
    public string EmbeddingProfile=>settings.EmbeddingModel+"@"+(embeddingDigest??throw new ProviderFailure("embedding_unavailable"));
    public OllamaProvider(AiSettings settings,HttpMessageHandler? handler=null)
    {
        this.settings=settings;
        client=new HttpClient(handler ?? new SocketsHttpHandler { AllowAutoRedirect=false,UseProxy=false }) { BaseAddress=AiSettings.Endpoint,Timeout=Timeout.InfiniteTimeSpan };
    }
    public async Task<string> Availability(CancellationToken cancellation)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var tags=await client.GetFromJsonAsync<JsonDocument>("api/tags",timeout.Token);
            var names=tags!.RootElement.GetProperty("models").EnumerateArray().Select(m=>m.GetProperty("name").GetString()).ToArray();
            return names.Contains(settings.GenerationModel)?"available":"model_missing";
        }
        catch(Exception error) when(error is HttpRequestException or JsonException or OperationCanceledException){return "unavailable";}
    }
    public async IAsyncEnumerable<string> Generate(IReadOnlyList<AiMessage> messages,[EnumeratorCancellation] CancellationToken cancellation)
    {
        if(messages.Count is <1 or >14 || messages.Sum(x=>x.Content.Length)>16000 || messages.Any(x=>x.Role is not ("system" or "user" or "assistant"))) throw new ProviderFailure("invalid_context");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);timeout.CancelAfter(TimeSpan.FromSeconds(120));
        var payload=new Dictionary<string,object>{{"model",settings.GenerationModel},{"messages",messages.Select(m=>new{role=m.Role,content=m.Content})},{"stream",true},{"think",false},{"keep_alive","30s"},{"options",new{temperature=0,num_ctx=4096,num_predict=512}}};
        if(messages[0].Role=="system" && messages[0].PassageSelection)
            payload["format"]=new{type="array",items=new{type="integer",minimum=1,maximum=6},maxItems=6};
        using var request=new HttpRequestMessage(HttpMethod.Post,"api/chat") { Content=JsonContent.Create(payload) };
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
        if(!response.IsSuccessStatusCode)throw new ProviderFailure("provider_unavailable");
        using var stream=await response.Content.ReadAsStreamAsync(timeout.Token);
        var total=0;var done=false;var pending="";
        // The approved installed qwen3:4b template opens <think> unconditionally,
        // even with think:false. Never release its implicit reasoning prefix.
        var awaitingQwenAnswer=settings.GenerationModel=="qwen3:4b";
        await foreach(var line in Lines(stream,timeout.Token))
        {
            using var json=JsonDocument.Parse(line);var root=json.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)throw new ProviderFailure("invalid_provider_frame");
            if(root.TryGetProperty("error",out _))throw new ProviderFailure("provider_error");
            if(root.TryGetProperty("message",out var envelope) && envelope.ValueKind!=JsonValueKind.Object)throw new ProviderFailure("invalid_provider_frame");
            if(root.TryGetProperty("message",out var message) && message.TryGetProperty("content",out var content))
            {
                if(content.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))throw new ProviderFailure("invalid_provider_frame");
                var text=content.GetString() ?? "";
                total+=text.Length;if(total>16000)throw new ProviderFailure("output_limit");
                pending+=text;
                if(awaitingQwenAnswer)
                {
                    var end=pending.IndexOf("</think>",StringComparison.OrdinalIgnoreCase);
                    if(end<0)continue;
                    pending=pending[(end+8)..];awaitingQwenAnswer=false;
                }
                if(pending.Contains("<think",StringComparison.OrdinalIgnoreCase)||pending.Contains("</think",StringComparison.OrdinalIgnoreCase))throw new ProviderFailure("unexpected_reasoning_output");
                // Hold possible tag prefixes across arbitrary NDJSON boundaries.
                var hold=0;
                foreach(var marker in new[]{"<think","</think"})
                    for(var n=1;n<marker.Length && n<=pending.Length;n++)
                        if(pending.EndsWith(marker[..n],StringComparison.OrdinalIgnoreCase))hold=Math.Max(hold,n);
                var safe=pending[..(pending.Length-hold)];pending=pending[(pending.Length-hold)..];
                if(safe.Length>0)yield return safe;
            }
            // Never expose message.thinking or any other internal provider fields.
            if(root.TryGetProperty("done",out var final))
            {
                if(final.ValueKind is not (JsonValueKind.True or JsonValueKind.False))throw new ProviderFailure("invalid_provider_frame");
                if(final.GetBoolean()){
                    if(root.TryGetProperty("done_reason",out var reason)&&reason.GetString()=="length")throw new ProviderFailure("output_limit");
                    done=true;break;
                }
            }
        }
        if(awaitingQwenAnswer)throw new ProviderFailure("reasoning_boundary_missing");
        if(!done)throw new ProviderFailure("provider_interrupted");
        if(pending.Length>0)yield return pending;
    }
    public async Task<float[][]> Embed(string[] texts,CancellationToken cancellation,bool query=false)
    {
        if(settings.EmbeddingModel=="" || texts.Length is <1 or >32 || texts.Any(t=>t.Length>4000))throw new ProviderFailure("invalid_embedding_request");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);timeout.CancelAfter(TimeSpan.FromSeconds(120));
        using var tags=await client.GetFromJsonAsync<JsonDocument>("api/tags",timeout.Token) ?? throw new ProviderFailure("embedding_unavailable");
        var name=settings.EmbeddingModel.Contains(':')?settings.EmbeddingModel:settings.EmbeddingModel+":latest";
        var entry=tags.RootElement.GetProperty("models").EnumerateArray().FirstOrDefault(m=>m.GetProperty("name").GetString()==name);
        if(entry.ValueKind==JsonValueKind.Undefined)throw new ProviderFailure("embedding_unavailable");
        var digest=entry.GetProperty("digest").GetString() ?? throw new ProviderFailure("embedding_unavailable");
        if(embeddingDigest!=null && embeddingDigest!=digest)throw new ProviderFailure("embedding_model_changed_restart_required");
        embeddingDigest=digest;
        var input=texts.Select(t=>settings.EmbeddingModel=="nomic-embed-text"?(query?"search_query: ":"search_document: ")+t:query?"Instruct: Retrieve relevant passages that answer the query.\nQuery: "+t:t).ToArray();
        using var response=await client.PostAsJsonAsync("api/embed",new{model=settings.EmbeddingModel,input,truncate=false,keep_alive="2m"},timeout.Token);
        if(!response.IsSuccessStatusCode)throw new ProviderFailure("embedding_unavailable");
        var data=await response.Content.ReadFromJsonAsync<EmbeddingResponse>(timeout.Token) ?? throw new ProviderFailure("invalid_embeddings");
        var vectors=data.Embeddings;
        if(vectors.Length!=texts.Length || vectors.Any(v=>v.Length is <1 or >4096 || v.Length!=vectors[0].Length || v.Any(x=>!float.IsFinite(x))))throw new ProviderFailure("incompatible_embeddings");
        return vectors;
    }
    public static async IAsyncEnumerable<string> Lines(Stream stream,[EnumeratorCancellation] CancellationToken cancellation)
    {
        var bytes=new List<byte>();var buffer=new byte[4096];
        while(true)
        {
            var count=await stream.ReadAsync(buffer,cancellation);if(count==0)break;
            for(var i=0;i<count;i++)
            {
                if(buffer[i]==10){if(bytes.Count>0){yield return new UTF8Encoding(false,true).GetString(bytes.ToArray()).TrimEnd('\r');bytes.Clear();}}
                else {bytes.Add(buffer[i]);if(bytes.Count>65536)throw new ProviderFailure("provider_frame_limit");}
            }
        }
        if(bytes.Count>0)yield return new UTF8Encoding(false,true).GetString(bytes.ToArray());
    }
    public void Dispose()=>client.Dispose();
    private sealed record EmbeddingResponse(float[][] Embeddings);
}
