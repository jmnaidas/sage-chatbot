using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sage.Api;

public sealed record EvidenceChunk(string DocumentId,string Version,string ChunkId,string Title,string Text,string Source,string Sha256){
    public Guid? Edition {get;init;}
    public Guid? Build {get;init;}
    public bool Historical {get;init;}
}
public sealed record EvidenceMatch(EvidenceChunk Chunk,double Score);
public interface IEvidenceRetriever
{
    Task<IReadOnlyList<EvidenceMatch>> Retrieve(string scope,string query,int topK,CancellationToken cancellation);
}

public sealed class KnowledgeSlice(IEmbeddingProvider embeddings) : IEvidenceRetriever
{
    public const string Scope="synthetic-m1b-v1";
    private readonly SemaphoreSlim gate=new(1,1);
    private EvidenceChunk[]? chunks;
    private float[][]? vectors;
    public async Task<IReadOnlyList<EvidenceMatch>> Retrieve(string scope,string query,int topK,CancellationToken cancellation)
    {
        if(scope!=Scope || topK is <1 or >5 || string.IsNullOrWhiteSpace(query) || query.Length>2000)throw new ProviderFailure("invalid_knowledge_scope");
        await gate.WaitAsync(cancellation);
        try
        {
            if(chunks==null)
            {
                using var stream=typeof(KnowledgeSlice).Assembly.GetManifestResourceStream("Sage.Api.SyntheticCorpus.json") ?? throw new ProviderFailure("corpus_unavailable");
                var corpus=await JsonSerializer.DeserializeAsync<Corpus>(stream,new JsonSerializerOptions{PropertyNameCaseInsensitive=true},cancellation) ?? throw new ProviderFailure("invalid_corpus");
                if(corpus.Documents.Length!=12 || corpus.Documents.Select(c=>c.ChunkId).Distinct(StringComparer.Ordinal).Count()!=12)throw new ProviderFailure("invalid_corpus");
                foreach(var chunk in corpus.Documents)
                    if(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chunk.Text))).ToLowerInvariant()!=chunk.Sha256)throw new ProviderFailure("corpus_hash_mismatch");
                var embedded=await embeddings.Embed(corpus.Documents.Select(c=>c.Text).ToArray(),cancellation);
                if(embedded.Length!=corpus.Documents.Length)throw new ProviderFailure("incompatible_embeddings");
                chunks=corpus.Documents;vectors=embedded;
            }
            var queryVector=(await embeddings.Embed([query],cancellation,true))[0];
            return chunks.Select((c,i)=>new EvidenceMatch(c,Cosine(vectors![i],queryVector)))
                .OrderByDescending(m=>m.Score).ThenBy(m=>m.Chunk.ChunkId,StringComparer.Ordinal).Take(topK).ToArray();
        }
        finally {gate.Release();}
    }
    public static double Cosine(float[] left,float[] right)
    {
        if(left.Length==0 || left.Length!=right.Length)throw new ProviderFailure("incompatible_embeddings");
        double dot=0,a=0,b=0;
        for(var i=0;i<left.Length;i++){if(!float.IsFinite(left[i])||!float.IsFinite(right[i]))throw new ProviderFailure("invalid_embeddings");dot+=(double)left[i]*right[i];a+=(double)left[i]*left[i];b+=(double)right[i]*right[i];}
        if(a==0||b==0)throw new ProviderFailure("invalid_embeddings");return dot/Math.Sqrt(a*b);
    }
    public static EvidenceChunk[] ValidateReferences(string answer,IReadOnlyList<EvidenceMatch> retrieved)
    {
        var allowed=retrieved.ToDictionary(x=>x.Chunk.ChunkId,x=>x.Chunk,StringComparer.Ordinal);
        var ids=Regex.Matches(answer,@"\[[^\]\r\n]{1,200}\]")
            .SelectMany(bracket=>Regex.Matches(bracket.Value,@"\bD\d{2}-C\d{2}\b").Select(m=>m.Value))
            .Distinct(StringComparer.Ordinal).ToArray();
        if(ids.Any(id=>!allowed.ContainsKey(id)))throw new ProviderFailure("invalid_evidence_reference");
        return ids.Select(id=>allowed[id]).ToArray();
    }
    public static string Excerpt(string text) => text;

    private static readonly Lazy<HashSet<EvidenceChunk>> Originals=new(()=>
    {
        using var stream=typeof(KnowledgeSlice).Assembly.GetManifestResourceStream("Sage.Api.SyntheticCorpus.json")!;
        if(Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()!=ConversationStore.Corpus)throw new InvalidDataException();
        stream.Position=0;
        return JsonSerializer.Deserialize<Corpus>(stream,new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Documents.ToHashSet();
    });
    public static bool IsOriginal(EvidenceChunk chunk)=>Originals.Value.Contains(chunk);
    private sealed record Corpus(string Version,EvidenceChunk[] Documents);
}

public sealed class TemporaryConversations
{
    private sealed record Conversation(string Mode,string Scope,List<AiMessage> Messages,DateTimeOffset Expires)
    {
        public Guid Revision { get; } = Guid.NewGuid();
    }
    private readonly Dictionary<string,Conversation> entries=new(StringComparer.Ordinal);
    private readonly object gate=new();
    public AiMessage[] Read(string session,string mode,string scope)
        => Snapshot(session,mode,scope).Messages;
    public (Guid Revision,AiMessage[] Messages) Snapshot(string session,string mode,string scope)
    {
        if(mode is not ("general" or "knowledge") || (mode=="general" ? scope!="" : scope!=KnowledgeSlice.Scope))throw new ProviderFailure("invalid_knowledge_scope");
        lock(gate)
        {
            foreach(var key in entries.Where(x=>x.Value.Expires<DateTimeOffset.UtcNow).Select(x=>x.Key).ToArray())entries.Remove(key);
            if(!entries.TryGetValue(session,out var c)||c.Mode!=mode||c.Scope!=scope)
            {
                if(!entries.ContainsKey(session)&&entries.Count>=1000)throw new ProviderFailure("conversation_capacity");
                c=new(mode,scope,[],DateTimeOffset.UtcNow.AddHours(1));entries[session]=c;
            }
            return (c.Revision,c.Messages.ToArray());
        }
    }
    public void Complete(string session,string prompt,string answer,Guid? revision=null)
    {
        lock(gate)
        {
            if(!entries.TryGetValue(session,out var c) || (revision.HasValue && c.Revision!=revision.Value))return;
            c.Messages.Add(new("user",prompt));c.Messages.Add(new("assistant",answer));
            while(c.Messages.Count>8 || c.Messages.Sum(m=>m.Content.Length)>8000)c.Messages.RemoveRange(0,2);
        }
    }
    public void Clear(string session){lock(gate)entries.Remove(session);}
}
