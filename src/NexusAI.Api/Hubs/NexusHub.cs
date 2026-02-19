using Microsoft.AspNetCore.SignalR;
using NexusAI.Core.Abstractions;

namespace NexusAI.Api.Hubs;

/// <summary>
/// SignalR hub for real-time bidirectional agent communication.
/// Supports streaming responses and multi-agent collaboration updates.
/// </summary>
public sealed class NexusHub(
    IAgentService agentService,
    ILogger<NexusHub> logger) : Hub
{
    /// <summary>
    /// Client calls this to send a message and receive streamed response.
    /// </summary>
    public async Task SendMessage(string agentName, string message, string? sessionId = null)
    {
        var connectionId = Context.ConnectionId;
        var effectiveSession = sessionId ?? connectionId;

        logger.LogDebug("SignalR message from {ConnectionId} to agent '{Agent}'", connectionId, agentName);

        await Clients.Caller.SendAsync("AgentTyping", agentName);

        try
        {
            var fullResponse = new System.Text.StringBuilder();

            await foreach (var chunk in agentService.RunStreamingAsync(
                agentName,
                message,
                effectiveSession,
                Context.ConnectionAborted))
            {
                if (!string.IsNullOrEmpty(chunk))
                {
                    fullResponse.Append(chunk);
                    // Send each token to client in real-time
                    await Clients.Caller.SendAsync("Token", chunk);
                }
            }

            // Signal completion with full response for storage
            await Clients.Caller.SendAsync("MessageComplete", new
            {
                session_id = effectiveSession,
                agent_name = agentName,
                full_response = fullResponse.ToString(),
                timestamp = DateTime.UtcNow
            });
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("SignalR stream cancelled for connection {ConnectionId}", connectionId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SignalR stream error for connection {ConnectionId}", connectionId);
            await Clients.Caller.SendAsync("Error", new { message = ex.Message });
        }
    }

    /// <summary>
    /// Join a named session group for collaborative features.
    /// </summary>
    public async Task JoinSession(string sessionId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"session:{sessionId}");
        logger.LogDebug("Connection {ConnectionId} joined session {SessionId}", Context.ConnectionId, sessionId);
    }

    /// <summary>
    /// Leave a session group.
    /// </summary>
    public async Task LeaveSession(string sessionId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"session:{sessionId}");
    }

    public override async Task OnConnectedAsync()
    {
        logger.LogDebug("SignalR client connected: {ConnectionId}", Context.ConnectionId);
        await Clients.Caller.SendAsync("Connected", new
        {
            connection_id = Context.ConnectionId,
            server_time = DateTime.UtcNow
        });

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        logger.LogDebug("SignalR client disconnected: {ConnectionId}", Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
