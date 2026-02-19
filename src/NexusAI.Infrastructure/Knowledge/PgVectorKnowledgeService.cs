using System.Text;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using NexusAI.Core.Abstractions;
using NexusAI.Core.Common;
using NexusAI.Core.Domain.Entities;
using NexusAI.Infrastructure.Database;
using Pgvector;
using UglyToad.PdfPig;

namespace NexusAI.Infrastructure.Knowledge;

/// <summary>
/// PostgreSQL + pgvector based knowledge service for RAG.
/// Uses cosine similarity search with HNSW index for fast retrieval.
/// </summary>
public sealed class PgVectorKnowledgeService(
    NexusDbContext dbContext,
    IEmbeddingService embeddingService,
    IOptions<PostgresVectorOptions> options,
    ILogger<PgVectorKnowledgeService> logger) : IKnowledgeService
{
    private readonly PostgresVectorOptions _opts = options.Value;

    /// <inheritdoc/>
    public async Task IngestTextAsync(string text, string title, string source, string collection = "default", CancellationToken ct = default)
    {
        logger.LogInformation("Ingesting text document: '{Title}' into collection '{Collection}'", title, collection);

        var document = new KnowledgeDocument
        {
            Title = title,
            Source = source,
            ContentType = "text/plain",
            SizeBytes = Encoding.UTF8.GetByteCount(text),
            CollectionName = collection
        };

        await dbContext.KnowledgeDocuments.AddAsync(document, ct);

        var chunks = ChunkText(text);
        logger.LogDebug("Created {Count} chunks from document '{Title}'", chunks.Count, title);

        await ProcessAndStoreChunksAsync(chunks, document.Id, collection, ct);
        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation("Successfully ingested document '{Title}' with {Count} chunks", title, chunks.Count);
    }

    /// <inheritdoc/>
    public async Task IngestFileAsync(Stream fileStream, string fileName, string collection = "default", CancellationToken ct = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        string text;

        logger.LogInformation("Ingesting file '{FileName}' ({Extension}) into collection '{Collection}'", fileName, extension, collection);

        text = extension switch
        {
            ".pdf" => ExtractPdfText(fileStream),
            ".txt" or ".md" or ".cs" or ".json" or ".yaml" or ".yml" => await ExtractPlainTextAsync(fileStream, ct),
            _ => throw new NotSupportedException($"File type '{extension}' is not supported for ingestion.")
        };

        await IngestTextAsync(text, Path.GetFileNameWithoutExtension(fileName), fileName, collection, ct);
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<DocumentChunk>> SearchAsync(
        string query,
        int topK = 5,
        string collection = "default",
        CancellationToken ct = default)
    {
        logger.LogDebug("Searching collection '{Collection}' for: '{Query}'", collection, query[..Math.Min(50, query.Length)]);

        var queryEmbedding = await embeddingService.GenerateAsync(query, ct);
        var queryVector = new Vector(queryEmbedding.ToArray());

        // Use pgvector cosine distance operator (<=>)
        var results = await dbContext.DocumentChunks
            .Where(c => c.CollectionName == collection && c.Embedding != null)
            .OrderBy(c => c.Embedding!.CosineDistance(queryVector))
            .Take(topK)
            .Select(c => new
            {
                c.Id,
                c.DocumentId,
                c.Content,
                c.ChunkIndex,
                c.TokenCount,
                Distance = c.Embedding!.CosineDistance(queryVector)
            })
            .ToListAsync(ct);

        return results
            .Where(r => (1f - r.Distance) >= _opts.MinRelevanceScore)
            .Select(r => new DocumentChunk
            {
                Id = r.Id,
                DocumentId = r.DocumentId,
                Content = r.Content,
                ChunkIndex = r.ChunkIndex,
                TokenCount = r.TokenCount,
                RelevanceScore = 1f - (float)r.Distance
            });
    }

    /// <inheritdoc/>
    public async Task<string> BuildContextAsync(string query, int topK = 5, string collection = "default", CancellationToken ct = default)
    {
        var chunks = await SearchAsync(query, topK, collection, ct);
        var chunkList = chunks.ToList();

        if (chunkList.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        sb.AppendLine("=== Relevant Knowledge Context ===");

        foreach (var (chunk, index) in chunkList.Select((c, i) => (c, i + 1)))
        {
            sb.AppendLine($"\n[Source {index}] (Relevance: {chunk.RelevanceScore:P0})");
            sb.AppendLine(chunk.Content);
        }

        sb.AppendLine("\n=== End of Context ===");
        return sb.ToString();
    }

    /// <inheritdoc/>
    public async Task<long> GetDocumentCountAsync(string collection = "default", CancellationToken ct = default)
        => await dbContext.KnowledgeDocuments.CountAsync(d => d.CollectionName == collection, ct);

    /// <inheritdoc/>
    public async Task DeleteCollectionAsync(string collection, CancellationToken ct = default)
    {
        logger.LogWarning("Deleting entire collection '{Collection}'", collection);

        var documentIds = await dbContext.KnowledgeDocuments
            .Where(d => d.CollectionName == collection)
            .Select(d => d.Id)
            .ToListAsync(ct);

        await dbContext.DocumentChunks
            .Where(c => c.CollectionName == collection)
            .ExecuteDeleteAsync(ct);

        await dbContext.KnowledgeDocuments
            .Where(d => d.CollectionName == collection)
            .ExecuteDeleteAsync(ct);

        logger.LogInformation("Deleted collection '{Collection}' with {Count} documents", collection, documentIds.Count);
    }

    // ─── Private helpers ──────────────────────────────────────────────────

    private async Task ProcessAndStoreChunksAsync(
        List<string> chunks,
        Guid documentId,
        string collection,
        CancellationToken ct)
    {
        // Batch embed for efficiency
        var embeddings = (await embeddingService.GenerateBatchAsync(chunks, ct)).ToList();

        var entities = chunks.Select((chunk, index) => new DocumentChunkEntity
        {
            DocumentId = documentId,
            CollectionName = collection,
            Content = chunk,
            ChunkIndex = index,
            TokenCount = EstimateTokenCount(chunk),
            Embedding = index < embeddings.Count
                ? new Vector(embeddings[index].ToArray())
                : null
        }).ToList();

        await dbContext.DocumentChunks.AddRangeAsync(entities, ct);
    }

    private List<string> ChunkText(string text)
    {
        var chunks = new List<string>();
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var currentChunk = new StringBuilder();
        var currentTokenCount = 0;

        // Token-aware chunking with overlap
        var previousChunkWords = new List<string>();

        foreach (var word in words)
        {
            var wordTokens = EstimateTokenCount(word);

            if (currentTokenCount + wordTokens > _opts.ChunkSize && currentChunk.Length > 0)
            {
                chunks.Add(currentChunk.ToString().Trim());

                // Start new chunk with overlap from previous
                currentChunk.Clear();
                currentTokenCount = 0;

                // Add overlap words from previous chunk
                var overlapWords = previousChunkWords.TakeLast(CalculateOverlapWordCount()).ToList();
                foreach (var overlapWord in overlapWords)
                {
                    currentChunk.Append(overlapWord).Append(' ');
                    currentTokenCount += EstimateTokenCount(overlapWord);
                }

                previousChunkWords.Clear();
            }

            currentChunk.Append(word).Append(' ');
            currentTokenCount += wordTokens;
            previousChunkWords.Add(word);
        }

        if (currentChunk.Length > 0)
            chunks.Add(currentChunk.ToString().Trim());

        return chunks;
    }

    private int CalculateOverlapWordCount()
    {
        // Approximate words for overlap token count
        return (int)(_opts.ChunkOverlap / 1.3);
    }

    private static int EstimateTokenCount(string text)
    {
        // Rough approximation: ~1.3 tokens per word
        return (int)(text.Split(' ').Length * 1.3);
    }

    private static string ExtractPdfText(Stream stream)
    {
        using var pdf = PdfDocument.Open(stream);
        var sb = new StringBuilder();

        foreach (var page in pdf.GetPages())
        {
            sb.AppendLine(page.Text);
        }

        return sb.ToString();
    }

    private static async Task<string> ExtractPlainTextAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(ct);
    }
}
