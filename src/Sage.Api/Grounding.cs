using System.Text.RegularExpressions;

namespace Sage.Api;

// Read-only sample catalog. Personal collections use LibrarySearch.
internal static class Grounding
{
    public static string EvidenceQuestion(string prompt) => prompt;
    public static EvidenceMatch[] Select(string prompt, IReadOnlyList<EvidenceMatch> candidates) =>
        candidates.Where(item => Regex.IsMatch(prompt, @"\bseats?\b", RegexOptions.IgnoreCase)
            && Regex.IsMatch(prompt, @"\b" + Regex.Escape(item.Chunk.Title) + @"\b", RegexOptions.IgnoreCase)).ToArray();

    public static bool HasConflict(IReadOnlyList<EvidenceMatch> candidates) =>
        candidates.GroupBy(x => x.Chunk.Title).Any(g => g.Select(m => m.Chunk.Text).Distinct().Count() > 1);

    public static string Conflict(string language) => AnswerPolicy.Refusal(language, false);

    public static EvidenceChunk[] Resolve(string output, IReadOnlyList<EvidenceMatch> selected) =>
        Regex.IsMatch(output, @"\A\s*(?:\[D\d{2}-C\d{2}\]\s*){1,5}\z")
            ? KnowledgeSlice.ValidateReferences(output, selected) : [];

    public static string Render(EvidenceChunk chunk, string language) => chunk.Text;
}
