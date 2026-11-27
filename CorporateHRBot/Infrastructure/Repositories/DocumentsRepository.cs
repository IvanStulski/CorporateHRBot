using CorporateHRBot.Entities;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory;

namespace CorporateHRBot.Infrastructure.Repositories;

public interface IDocumentsRepository
{
    Task DeleteDocumentChunksByFileNameAsync(string fileName);
    Task<List<DocumentChunkEntity>> GetDocumentChunksByFileNameAsync(string fileName);
    Task<List<DocumentChunkEntity>> GetChunksByQueryAsync(string query, int top, float[] embeddings);
    Task AddChunksAsync(IEnumerable<DocumentChunkEntity> chunk);
}

public sealed class DocumentsRepository : IDocumentsRepository
{
    private const int RetrievalCandidatesMultiplier = 10;
    private const int ReciprocalRankFusionConstant = 60;

    private readonly HrRagDbContext _dbContext;
    
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "и", "в", "во", "на", "с", "со", "по", "к", "ко",
        "о", "об", "от", "до", "за", "из", "у", "а", "но",
        "или", "не", "ли", "что", "как", "если", "это",
        "мне", "мой", "моя", "мои", "для", "про", "при",
        "есть", "будет", "быть", "можно", "нужно", "хочу",
        "какой", "какая", "какие", "сколько" 
    };

    public DocumentsRepository(HrRagDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddChunksAsync(IEnumerable<DocumentChunkEntity> chunks)
    {
        await _dbContext.DocumentChunks.AddRangeAsync(chunks);
    }

    public async Task DeleteDocumentChunksByFileNameAsync(string fileName)
    {
        await _dbContext.DocumentChunks
            .Where(x => x.FileName == fileName)
            .ExecuteDeleteAsync();
    }

    public async Task<List<DocumentChunkEntity>> GetDocumentChunksByFileNameAsync(string fileName)
    {
        return await _dbContext.DocumentChunks.AsNoTracking()
            .Where(x => x.FileName == fileName)
            .ToListAsync();
    }

    public async Task<List<DocumentChunkEntity>> GetChunksByQueryAsync(string query, int topK, float[] queryEmbeddings)
    {
        int candidateCount = Math.Max(topK * RetrievalCandidatesMultiplier, topK);
        
        var vectorResults = await SearchByVectorAsync(query, candidateCount, queryEmbeddings);
        var keywordResults = await SearchByKeywordsAsync(query, candidateCount);

        var mergedResults = MergeByReciprocalRankFusion(vectorResults, keywordResults);

        return mergedResults
                .OrderByDescending(x => x.Score)
                .Take(topK)
                .Select(x => x.Chunk)
                .ToList();
    }

    private static List<SearchResult> MergeByReciprocalRankFusion(
    IReadOnlyList<SearchResult> vectorResults,
    IReadOnlyList<SearchResult> keywordResults)
    {
        var mergedScores = new Dictionary<int, SearchResult>();

        for (int index = 0; index < vectorResults.Count; index++)
        {
            SearchResult result = vectorResults[index];

            int rank = index + 1;

            float rrfScore = 1f / (ReciprocalRankFusionConstant + rank);

            AddRrfScore(
                mergedScores,
                result.Chunk,
                rrfScore);
        }

        for (int index = 0; index < keywordResults.Count; index++)
        {
            SearchResult result = keywordResults[index];

            int rank = index + 1;

            float rrfScore = 1f / (ReciprocalRankFusionConstant + rank);

            AddRrfScore(
                mergedScores,
                result.Chunk,
                rrfScore);
        }

        return mergedScores.Values.ToList();
    }

    private static void AddRrfScore(Dictionary<int, SearchResult> mergedScores, DocumentChunkEntity chunk, float rrfScore)
    {
        if (mergedScores.TryGetValue(chunk.ChunkIndex, out SearchResult? existing))
        {
            mergedScores[chunk.ChunkIndex] = existing with
            {
                Score = existing.Score + rrfScore
            };

            return;
        }

        mergedScores[chunk.ChunkIndex] = new SearchResult(
            chunk,
            rrfScore);
    }

    private async Task<IReadOnlyList<SearchResult>> SearchByVectorAsync(string query, int topK, float[] queryEmbeddings)
    {
        var queryVector = new SqlVector<float>(queryEmbeddings);

        return await _dbContext.DocumentChunks
            .AsNoTracking()
            .Where(x => x.Embeddings != null)
            .Select(x => new SearchResult(x, EF.Functions.VectorDistance(
                "cosine",
                x.Embeddings.Value,
                queryVector)))
            .OrderByDescending(x => x.Score)
            .Take(topK)
            .ToListAsync();
    }

    private async Task<IReadOnlyList<SearchResult>> SearchByKeywordsAsync(string query,int topK)
    {
        string fullTextQuery = BuildFullTextQuery(query);

        var lexicalResuls = await _dbContext.LexicalSearchResults
            .FromSql($"""
            EXEC dbo.SearchDocumentChunksByKeywords
                @SearchQuery = {fullTextQuery},
                @TopK = {topK}
            """)
            .AsNoTracking()
            .ToListAsync();

        var lexicalResultIds = lexicalResuls.Select(x => x.Id).ToArray();

        var lexicalChunks = await _dbContext.DocumentChunks
            .AsNoTracking()
            .Where(x => lexicalResultIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id);

        return lexicalResuls
                .Where(hit => lexicalChunks.ContainsKey(hit.Id))
                .Select(hit => new SearchResult(
                    lexicalChunks[hit.Id],
                    NormalizeFullTextRank(hit.Rank)))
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

    private static float NormalizeFullTextRank(int rank)
    {
        return Math.Clamp(rank / 1000f, 0f, 1f);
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