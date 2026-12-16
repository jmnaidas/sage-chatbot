using Sage.Api;
using Xunit;
using System.Text.Json;

public class WorkshopTests
{
    [Fact]
    public void PublicCatalogMatchesEmbeddedResource()
    {
        using var stream = typeof(KnowledgeSlice).Assembly.GetManifestResourceStream("Sage.Api.SyntheticCorpus.json")!;
        using var doc = JsonDocument.Parse(stream);
        var samples = doc.RootElement.GetProperty("Documents").Deserialize<EvidenceChunk[]>()!;
        Assert.Equal(12, samples.Length);
        foreach (var item in samples)
        {
            Assert.True(KnowledgeSlice.IsOriginal(item));
            Assert.False(KnowledgeSlice.IsOriginal(item with { Text = "modified" }));
            Assert.Equal(item.Sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(item.Text))));
        }
        Assert.Throws<ProviderFailure>(() => KnowledgeSlice.ValidateReferences("[D99-C01]", []));
    }
}
