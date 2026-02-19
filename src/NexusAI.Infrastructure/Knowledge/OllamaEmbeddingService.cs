using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NexusAI.Core.Abstractions;
using NexusAI.Core.Common;

namespace NexusAI.Infrastructure.Knowledge;

/// <summary>
/// Embedding service backed by Ollama's nomic-embed-text model.
/// Implements batch processing for efficiency.
/// </summary>
public sealed class OllamaEmbeddingService(
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    IOptions<OllamaOptions> options,
    ILogger<OllamaEmbeddingService> logger) : IEmbeddingService
{
    private readonly OllamaOptions _opts = options.Value;

    // nomic-embed-text produces 768-dim vectors by default
    public int Dimensions => 768;

    /// <inheritdoc/>
    public async Task<ReadOnlyMemory<float>> GenerateAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return ReadOnlyMemory<float>.Empty;

        try
        {
            var result = await embeddingGenerator.GenerateEmbeddingAsync(text, cancellationToken: ct);
            return result.Vector;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to generate embedding for text (length: {Length})", text.Length);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<ReadOnlyMemory<float>>> GenerateBatchAsync(
        IEnumerable<string> texts,
        CancellationToken ct = default)
    {
        var textList = texts.ToList();
        if (textList.Count == 0) return [];

        logger.LogDebug("Generating embeddings for {Count} chunks", textList.Count);

        try
        {
            // Process in batches of 32 to avoid overwhelming Ollama
            const int batchSize = 32;
            var results = new List<ReadOnlyMemory<float>>();

            for (var i = 0; i < textList.Count; i += batchSize)
            {
                var batch = textList.Skip(i).Take(batchSize).ToList();
                var batchResults = await embeddingGenerator.GenerateAsync(batch, cancellationToken: ct);
                results.AddRange(batchResults.Select(e => e.Vector));

                if (i + batchSize < textList.Count)
                {
                    // Small delay between batches to prevent overload
                    await Task.Delay(50, ct);
                }
            }

            return results;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to generate batch embeddings for {Count} texts", textList.Count);
            throw;
        }
    }
}
