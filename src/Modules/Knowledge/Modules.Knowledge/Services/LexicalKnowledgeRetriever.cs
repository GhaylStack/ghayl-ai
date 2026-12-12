using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using Microsoft.EntityFrameworkCore;

namespace GhaylAI.Modules.Knowledge.Services;

/// <summary>A swappable, authorization-preserving retrieval boundary. This implementation is explicitly lexical.</summary>
public interface IKnowledgeRetriever
{
    string Mode => "lexical";
    Task<IReadOnlyList<CitationDto>> RetrieveAsync(SearchRequest request, CancellationToken cancellationToken);
}

public sealed partial class LexicalKnowledgeRetriever(KnowledgeDbContext db, KnowledgeAccess access) : IKnowledgeRetriever
{
    private const int MaximumCandidateChunks = 20_000;
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "ما", "ماذا", "من", "في", "عن", "الي", "علي", "هل", "كيف", "متي", "لماذا", "كم", "هي", "هو", "هى",
        "هذا", "هذه", "ذلك", "تلك", "التي", "الذي", "ان", "او", "مع", "بين", "كل", "لي", "لنا", "اريد", "يرجي",
        "the", "a", "an", "is", "are", "was", "were", "what", "when", "where", "how", "why", "of", "to", "for",
        "in", "on", "and", "or", "my", "can", "could", "please", "tell", "me", "do", "does", "with",
    };

    public async Task<IReadOnlyList<CitationDto>> RetrieveAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        string query = KnowledgeValidation.RequiredText(request.Query, 2000, "Query");
        if (request.Limit is < 1 or > 10) throw KnowledgeValidation.Invalid("Limit must be between 1 and 10.");
        if (request.CollectionId is { } collectionId)
            await access.RequireCollectionAsync(collectionId, false, cancellationToken).ConfigureAwait(false);
        var terms = Tokens(query).ToHashSet(StringComparer.Ordinal);
        if (terms.Count == 0) return [];
        // Both scope and the current document revision are applied in SQL, before candidate text is read.
        var permittedDocuments = access.ReadableDocuments().Where(d => request.CollectionId == null || d.CollectionId == request.CollectionId);
        var candidates = await (from chunk in db.Chunks.AsNoTracking()
            join document in permittedDocuments.AsNoTracking() on chunk.DocumentId equals document.Id
            where chunk.DocumentVersion == document.Version
            orderby chunk.Id
            select new Candidate(chunk.Id, document.Id, document.Version, document.Title, document.FileName,
                chunk.Text, chunk.PageNumber, chunk.Section))
            .Take(MaximumCandidateChunks + 1).ToArrayAsync(cancellationToken).ConfigureAwait(false);
        if (candidates.Length > MaximumCandidateChunks)
            throw KnowledgeValidation.Invalid("This local lexical index is too large for a single request. Choose a smaller collection.");
        var ranked = candidates.Select(c => new { Candidate = c, Score = Score(terms, c.Text, c.Title) })
            .Where(r => r.Score > 0).OrderByDescending(r => r.Score).ThenBy(r => r.Candidate.Id)
            .Take(request.Limit).Select((r, i) => ToCitation(r.Candidate, i + 1, r.Score)).ToArray();
        return ranked;
    }

    internal static double Score(IReadOnlySet<string> terms, string text, string title)
    {
        var words = Tokens(text).ToArray();
        var distinct = words.ToHashSet(StringComparer.Ordinal);
        int matched = terms.Count(distinct.Contains);
        if (matched == 0 || (terms.Count > 2 && matched < 2)) return 0;
        double coverage = (double)matched / terms.Count;
        if (coverage < 0.25) return 0;
        var titleTerms = Tokens(title).ToHashSet(StringComparer.Ordinal);
        double titleBonus = (double)terms.Count(titleTerms.Contains) / terms.Count * 0.15;
        double frequency = words.Count(terms.Contains) / (double)Math.Max(1, words.Length);
        return Math.Round(coverage + titleBonus + Math.Min(frequency, 0.2), 4);
    }

    public static IEnumerable<string> Tokens(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return TokenizeNormalized(Normalize(value));
    }

    private static IEnumerable<string> TokenizeNormalized(string normalized)
    {
        foreach (string value in WordPattern().Matches(normalized).Select(match => match.Value))
        {
            string term = value;
            if (StopWords.Contains(term)) continue;
            if (term.Length > 5 && (term.StartsWith("بال", StringComparison.Ordinal) || term.StartsWith("كال", StringComparison.Ordinal))) term = term[3..];
            else if (term.Length > 4 && term.StartsWith("لل", StringComparison.Ordinal)) term = term[2..];
            else if (term.Length > 3 && term.StartsWith("ال", StringComparison.Ordinal)) term = term[2..];
            if (term.Length > 1 || char.IsDigit(term[0])) yield return term;
        }
    }

    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var result = new StringBuilder(value.Length);
        foreach (char letter in value.Normalize(NormalizationForm.FormKC))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(letter) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark || letter == 'ـ') continue;
            result.Append(letter switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا', 'ى' => 'ي', 'ؤ' => 'و', 'ئ' => 'ي',
                >= '٠' and <= '٩' => (char)('0' + letter - '٠'),
                >= '۰' and <= '۹' => (char)('0' + letter - '۰'),
                _ => char.ToLowerInvariant(letter),
            });
        }
        return result.ToString();
    }

    private static CitationDto ToCitation(Candidate c, int number, double score) =>
        new(number, c.DocumentId, c.Version, c.Title, c.FileName, c.Id, c.Page, c.Section, c.Text, score,
            $"/api/v1/knowledge/documents/{c.DocumentId}?version={c.Version.ToString(CultureInfo.InvariantCulture)}");

    private sealed record Candidate(Guid Id, Guid DocumentId, int Version, string Title, string FileName,
        string Text, int? Page, string Section);

    [GeneratedRegex(@"[\p{L}\p{Nd}]+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WordPattern();
}

