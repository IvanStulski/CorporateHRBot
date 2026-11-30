using CorporateHRBot.Entities;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;

namespace CorporateHRBot.Infrastructure.Repositories;

public interface IDocumentsRepository
{
    Task DeleteDocumentChunksByFileNameAsync(string fileName, CancellationToken cancellationToken);
    Task<List<DocumentChunkEntity>> GetDocumentChunksByFileNameAsync(string fileName, CancellationToken cancellationToken);
    Task<List<DocumentChunkEntity>> GetChunksByQueryAsync(string query, int top, float[] embeddings, CancellationToken cancellationToken);
    Task AddChunksAsync(IEnumerable<DocumentChunkEntity> chunk, CancellationToken cancellationToken);
}

public sealed class DocumentsRepository : IDocumentsRepository
{
    private const int RetrievalCandidatesMultiplier = 10;
    private const int ReciprocalRankFusionConstant = 60;

    private readonly HrRagDbContext _dbContext;
    
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        // Russian
        "и", "в", "во", "на", "с", "со", "по", "к", "ко",
        "о", "об", "от", "до", "за", "из", "у", "а", "но",
        "или", "не", "ли", "что", "как", "если", "это",
        "мне", "мой", "моя", "мои", "для", "про", "при",
        "есть", "будет", "быть", "можно", "нужно", "хочу",
        "какой", "какая", "какие", "сколько",

        // English
        "a", "an", "the", "and", "or", "but",
        "is", "are", "was", "were", "be", "been",
        "to", "of", "in", "on", "at", "for", "from",
        "with", "by", "as", "into", "about",
        "what", "where", "when", "why", "who", "how",
        "can", "could", "should", "would",
        "do", "does", "did",
        "this", "that", "these", "those"
    };

    public DocumentsRepository(HrRagDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddChunksAsync(IEnumerable<DocumentChunkEntity> chunks, CancellationToken cancellationToken)
    {
        await _dbContext.DocumentChunks.AddRangeAsync(chunks, cancellationToken);
    }

    public async Task DeleteDocumentChunksByFileNameAsync(string fileName, CancellationToken cancellationToken)
    {
        await _dbContext.DocumentChunks
            .Where(x => x.FileName == fileName)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<List<DocumentChunkEntity>> GetDocumentChunksByFileNameAsync(string fileName, CancellationToken cancellationToken)
    {
        return await _dbContext.DocumentChunks.AsNoTracking()
            .Where(x => x.FileName == fileName)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<DocumentChunkEntity>> GetChunksByQueryAsync(string query, int topK, float[] queryEmbeddings, CancellationToken cancellationToken)
    {
        int candidateCount = Math.Max(topK * RetrievalCandidatesMultiplier, topK);
        
        var vectorResults = await SearchByVectorAsync(candidateCount, queryEmbeddings, cancellationToken);
        var keywordResults = await SearchByKeywordsAsync(query, candidateCount, cancellationToken);

        var mergedResults = MergeByReciprocalRankFusion(vectorResults, keywordResults);

        return mergedResults
                .OrderByDescending(x => x.Score)
                .Where(x => x.Score > 0.25)
                .Take(topK)
                .Select(x => x.Chunk)
                .ToList();
    }

    private static List<SearchResult> MergeByReciprocalRankFusion(
    IReadOnlyList<SearchResult> vectorResults,
    IReadOnlyList<SearchResult> keywordResults)
    {
        var mergedScores = new Dictionary<Guid, SearchResult>();

        AddResultsToRrfScore(mergedScores, vectorResults);
        AddResultsToRrfScore(mergedScores, keywordResults);

        return mergedScores.Values.ToList();
    }

    private static void AddResultsToRrfScore(Dictionary<Guid, SearchResult> mergedScores, IReadOnlyList<SearchResult> results)
    {
        for (int index = 0; index < results.Count; index++)
        {
            SearchResult result = results[index];

            int rank = index + 1;

            double rrfScore = 1d /
                (ReciprocalRankFusionConstant + rank);

            Guid chunkId = result.Chunk.Id;

            if (mergedScores.TryGetValue(chunkId, out SearchResult? existing))
            {
                mergedScores[chunkId] = existing with
                {
                    Score = existing.Score + rrfScore
                };
            }
            else
            {
                mergedScores[chunkId] = new SearchResult(
                    result.Chunk,
                    rrfScore);
            }
        }
    }

    private async Task<IReadOnlyList<SearchResult>> SearchByVectorAsync(int topK, float[] queryEmbeddings, CancellationToken cancellationToken)
    {
        var queryVector = new SqlVector<float>(queryEmbeddings);

        return await _dbContext.DocumentChunks
            .AsNoTracking()
            .Where(x => x.Embeddings != null)
            .Select(x => new SearchResult(x, EF.Functions.VectorDistance(
                "cosine",
                x.Embeddings.Value,
                queryVector)))
            .OrderBy(x => x.Score)
            .Take(topK)
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<SearchResult>> SearchByKeywordsAsync(string query,int topK, CancellationToken cancellationToken)
    {
        string fullTextQuery = BuildFullTextQuery(query);

        if (string.IsNullOrWhiteSpace(fullTextQuery))
        {
            return [];
        }

        var lexicalResults = await _dbContext.LexicalSearchResults
            .FromSql($"""
            EXEC dbo.SearchDocumentChunksByKeywords
                @SearchQuery = {fullTextQuery},
                @TopK = {topK}
            """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var lexicalResultIds = lexicalResults.Select(x => x.Id).ToArray();

        var lexicalChunks = await _dbContext.DocumentChunks
            .AsNoTracking()
            .Where(x => lexicalResultIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        return lexicalResults
                .Where(hit => lexicalChunks.ContainsKey(hit.Id))
                .Select(hit => new SearchResult(
                    lexicalChunks[hit.Id],
                    hit.Rank))
                .ToList();
    }

    private static string BuildFullTextQuery(string query)
    {
        string[] keywords = ExtractKeywords(query);

        if (keywords.Length == 0)
        {
            return string.Empty;
        }

        return string.Join(
            " OR ",
            keywords.Select(keyword =>
            {
                string safeKeyword = keyword.Replace("\"", string.Empty);

                return $"FORMSOF(INFLECTIONAL, \"{safeKeyword}\")";
            }));
    }

    private static string[] ExtractKeywords(string query)
    {
        return query
            .ToLowerInvariant()
            .Split(
                [' ', ',', '.', '!', '?', ':', ';', '"', '\'', '(', ')', '[', ']', '-', '\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Trim())
            .Where(word => word.Length >= 3)
            .Where(word => !StopWords.Contains(word))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

public record SearchResult(DocumentChunkEntity Chunk, double Score);