using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using NexusAI.Core.Abstractions;
using NexusAI.Core.Domain.Entities;

namespace NexusAI.Infrastructure.Cache;

/// <summary>
/// Redis-backed session memory for short-term conversation history.
/// Falls back gracefully if Redis is unavailable.
/// </summary>
public sealed class RedisSessionMemory(
    IDistributedCache cache,
    ILogger<RedisSessionMemory> logger) : ISessionMemory
{
    private static string HistoryKey(string sessionId) => $"nexus:session:{sessionId}:history";
    private static string SessionKey(string sessionId) => $"nexus:session:{sessionId}:meta";

    private static readonly DistributedCacheEntryOptions CacheOptions = new()
    {
        SlidingExpiration = TimeSpan.FromHours(24),
        AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(7)
    };

    /// <inheritdoc/>
    public async Task<List<ChatMessage>> GetHistoryAsync(
        string sessionId,
        int maxMessages = 20,
        CancellationToken ct = default)
    {
        try
        {
            var json = await cache.GetStringAsync(HistoryKey(sessionId), ct);
            if (json is null) return [];

            var messages = JsonSerializer.Deserialize<List<ChatMessage>>(json) ?? [];
            return messages.TakeLast(maxMessages).ToList();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to retrieve session history from cache for session {SessionId}", sessionId);
            return [];
        }
    }

    /// <inheritdoc/>
    public async Task AddMessageAsync(string sessionId, ChatMessage message, CancellationToken ct = default)
    {
        try
        {
            var history = await GetHistoryAsync(sessionId, maxMessages: 200, ct);
            history.Add(message);

            // Keep last 200 messages in cache (trim older ones)
            if (history.Count > 200)
                history = history.TakeLast(200).ToList();

            var json = JsonSerializer.Serialize(history);
            await cache.SetStringAsync(HistoryKey(sessionId), json, CacheOptions, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to add message to cache for session {SessionId}", sessionId);
        }
    }

    /// <inheritdoc/>
    public async Task ClearAsync(string sessionId, CancellationToken ct = default)
    {
        try
        {
            await cache.RemoveAsync(HistoryKey(sessionId), ct);
            await cache.RemoveAsync(SessionKey(sessionId), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to clear session {SessionId} from cache", sessionId);
        }
    }

    /// <inheritdoc/>
    public async Task<ChatSession?> GetSessionAsync(string sessionId, CancellationToken ct = default)
    {
        try
        {
            var json = await cache.GetStringAsync(SessionKey(sessionId), ct);
            if (json is null) return null;

            return JsonSerializer.Deserialize<ChatSession>(json);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to retrieve session {SessionId} metadata from cache", sessionId);
            return null;
        }
    }
}
