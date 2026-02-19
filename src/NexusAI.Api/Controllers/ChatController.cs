using System.Net.Mime;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using NexusAI.Api.Models;
using NexusAI.Core.Abstractions;

namespace NexusAI.Api.Controllers;

/// <summary>
/// Handles chat interactions with AI agents.
/// Supports both standard request/response and SSE streaming.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class ChatController(
    IAgentService agentService,
    ISessionMemory sessionMemory,
    ILogger<ChatController> logger) : ControllerBase
{
    /// <summary>Send a message to an agent and get a complete response.</summary>
    [HttpPost("send")]
    [ProducesResponseType(typeof(ApiResponse<ChatResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SendMessageAsync(
        [FromBody] ChatRequest request,
        CancellationToken ct = default)
    {
        var sessionId = request.SessionId ?? Guid.NewGuid().ToString();
        var sw = System.Diagnostics.Stopwatch.StartNew();

        logger.LogInformation("Chat request to agent '{Agent}' session '{Session}'",
            request.AgentName, sessionId);

        try
        {
            var response = await agentService.RunAsync(
                request.AgentName,
                request.Message,
                sessionId,
                ct);

            sw.Stop();

            var traceId = HttpContext.TraceIdentifier;

            return Ok(ApiResponse<ChatResponse>.Ok(new ChatResponse
            {
                SessionId = sessionId,
                AgentName = request.AgentName,
                Message = response,
                Duration = sw.Elapsed,
                Timestamp = DateTime.UtcNow
            }, traceId));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Chat failed for agent '{Agent}'", request.AgentName);
            return StatusCode(500, ApiResponse<ChatResponse>.Fail($"Agent error: {ex.Message}"));
        }
    }

    /// <summary>
    /// Stream agent response token by token using Server-Sent Events (SSE).
    /// Clients should set Accept: text/event-stream.
    /// </summary>
    [HttpPost("stream")]
    [Produces("text/event-stream")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task StreamMessageAsync(
        [FromBody] ChatRequest request,
        CancellationToken ct = default)
    {
        var sessionId = request.SessionId ?? Guid.NewGuid().ToString();

        // Configure SSE response
        Response.Headers.Append("Content-Type", "text/event-stream");
        Response.Headers.Append("Cache-Control", "no-cache");
        Response.Headers.Append("X-Accel-Buffering", "no");
        Response.Headers.Append("Connection", "keep-alive");
        Response.Headers.Append("X-Session-Id", sessionId);

        logger.LogInformation("SSE stream started for agent '{Agent}' session '{Session}'",
            request.AgentName, sessionId);

        try
        {
            await foreach (var chunk in agentService.RunStreamingAsync(
                request.AgentName,
                request.Message,
                sessionId,
                ct))
            {
                var sseChunk = new StreamChunk
                {
                    SessionId = sessionId,
                    Content = chunk,
                    IsComplete = false
                };

                var sseData = $"data: {JsonSerializer.Serialize(sseChunk)}\n\n";
                await Response.WriteAsync(sseData, Encoding.UTF8, ct);
                await Response.Body.FlushAsync(ct);
            }

            // Send completion event
            var doneChunk = new StreamChunk
            {
                SessionId = sessionId,
                Content = string.Empty,
                IsComplete = true
            };

            await Response.WriteAsync($"data: {JsonSerializer.Serialize(doneChunk)}\n\n", ct);
            await Response.WriteAsync("event: done\ndata: {}\n\n", ct);
            await Response.Body.FlushAsync(ct);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("SSE stream cancelled for session '{Session}'", sessionId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SSE stream error for session '{Session}'", sessionId);

            var errorChunk = new StreamChunk
            {
                SessionId = sessionId,
                Content = string.Empty,
                IsComplete = true,
                Error = ex.Message
            };

            await Response.WriteAsync($"data: {JsonSerializer.Serialize(errorChunk)}\n\n", ct);
        }
    }

    /// <summary>Get conversation history for a session.</summary>
    [HttpGet("history/{sessionId}")]
    [ProducesResponseType(typeof(ApiResponse<List<object>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistoryAsync(
        [FromRoute] string sessionId,
        [FromQuery] int maxMessages = 50,
        CancellationToken ct = default)
    {
        var history = await sessionMemory.GetHistoryAsync(sessionId, maxMessages, ct);

        var messages = history.Select(m => new
        {
            id = m.Id,
            role = m.Role,
            content = m.Content,
            agent_name = m.AgentName,
            created_at = m.CreatedAt
        }).ToList();

        return Ok(ApiResponse<object>.Ok(new
        {
            session_id = sessionId,
            message_count = messages.Count,
            messages
        }));
    }

    /// <summary>Clear a conversation session.</summary>
    [HttpDelete("session/{sessionId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ClearSessionAsync(
        [FromRoute] string sessionId,
        CancellationToken ct = default)
    {
        await sessionMemory.ClearAsync(sessionId, ct);
        logger.LogInformation("Session '{SessionId}' cleared.", sessionId);
        return NoContent();
    }

    /// <summary>List all available agents.</summary>
    [HttpGet("agents")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public IActionResult GetAgents([FromServices] IAgentRegistry registry)
    {
        var agents = registry.GetAll().Select(a => new
        {
            name = a.Name,
            display_name = a.DisplayName,
            description = a.Description,
            model = a.ModelId,
            tools = a.Tools,
            capabilities = a.Capabilities
        });

        return Ok(ApiResponse<object>.Ok(agents));
    }
}
