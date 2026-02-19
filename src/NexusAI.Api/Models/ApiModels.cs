using System.ComponentModel.DataAnnotations;
using NexusAI.Core.Domain.Entities;

namespace NexusAI.Api.Models;

// ───────────────────────────────────────────
//  Chat DTOs
// ───────────────────────────────────────────

/// <summary>Request to send a message to an agent.</summary>
public sealed class ChatRequest
{
    [Required, MinLength(1), MaxLength(32_000)]
    public string Message { get; set; } = string.Empty;

    [MaxLength(128)]
    public string AgentName { get; set; } = "nexus";

    [MaxLength(64)]
    public string? SessionId { get; set; }

    public bool UseRAG { get; set; } = true;

    public Dictionary<string, object> Options { get; set; } = [];
}

/// <summary>Response from an agent chat interaction.</summary>
public sealed class ChatResponse
{
    public string SessionId { get; set; } = string.Empty;
    public string AgentName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public bool HasRagContext { get; set; }
    public int TokensUsed { get; set; }
    public TimeSpan Duration { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

/// <summary>Streaming token chunk from SSE.</summary>
public sealed class StreamChunk
{
    public string SessionId { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public bool IsComplete { get; set; }
    public string? Error { get; set; }
}

// ───────────────────────────────────────────
//  Knowledge DTOs
// ───────────────────────────────────────────

/// <summary>Request to ingest text directly.</summary>
public sealed class IngestTextRequest
{
    [Required, MinLength(10)]
    public string Content { get; set; } = string.Empty;

    [Required, MaxLength(256)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(512)]
    public string? Source { get; set; }

    [MaxLength(128)]
    public string Collection { get; set; } = "default";

    public Dictionary<string, string> Tags { get; set; } = [];
}

/// <summary>Request for semantic search.</summary>
public sealed class SearchRequest
{
    [Required, MinLength(3), MaxLength(1000)]
    public string Query { get; set; } = string.Empty;

    [Range(1, 20)]
    public int TopK { get; set; } = 5;

    [MaxLength(128)]
    public string Collection { get; set; } = "default";
}

/// <summary>Search result item.</summary>
public sealed class SearchResultItem
{
    public Guid DocumentId { get; set; }
    public string Content { get; set; } = string.Empty;
    public float RelevanceScore { get; set; }
    public int ChunkIndex { get; set; }
}

// ───────────────────────────────────────────
//  Agent Management DTOs
// ───────────────────────────────────────────

/// <summary>Request to run a specific agent with custom config.</summary>
public sealed class RunAgentRequest
{
    [Required, MaxLength(128)]
    public string AgentName { get; set; } = string.Empty;

    [Required, MinLength(1), MaxLength(32_000)]
    public string Input { get; set; } = string.Empty;

    public List<string> EnabledTools { get; set; } = [];

    public string? CustomInstructions { get; set; }

    public bool Stream { get; set; }
}

/// <summary>Request for multi-agent sequential workflow.</summary>
public sealed class WorkflowRequest
{
    [Required, MaxLength(128)]
    public string WorkflowName { get; set; } = string.Empty;

    [Required, MinLength(1)]
    public string Input { get; set; } = string.Empty;

    [Required, MinLength(1)]
    public List<WorkflowStepDto> Steps { get; set; } = [];
}

/// <summary>DTO for a workflow step definition.</summary>
public sealed class WorkflowStepDto
{
    [Required, MaxLength(128)]
    public string AgentName { get; set; } = string.Empty;

    [MaxLength(256)]
    public string StepName { get; set; } = string.Empty;

    public string? PromptTemplate { get; set; }

    public bool PassOutputToNext { get; set; } = true;

    public bool ContinueOnError { get; set; }
}

// ───────────────────────────────────────────
//  Evaluation DTOs
// ───────────────────────────────────────────

/// <summary>Request to evaluate an agent response.</summary>
public sealed class EvaluateRequest
{
    [Required]
    public string Question { get; set; } = string.Empty;

    [Required]
    public string Answer { get; set; } = string.Empty;

    public string? GroundTruth { get; set; }
}

/// <summary>Evaluation response summary.</summary>
public sealed class EvaluationResponse
{
    public float OverallScore { get; set; }
    public float RelevanceScore { get; set; }
    public float CoherenceScore { get; set; }
    public float GroundednessScore { get; set; }
    public float SafetyScore { get; set; }
    public string? Feedback { get; set; }
    public string Grade => OverallScore switch
    {
        >= 0.9f => "A",
        >= 0.8f => "B",
        >= 0.7f => "C",
        >= 0.6f => "D",
        _ => "F"
    };
}

// ───────────────────────────────────────────
//  API Standard Responses
// ───────────────────────────────────────────

/// <summary>Standard API response wrapper.</summary>
public sealed class ApiResponse<T>
{
    public bool Success { get; init; }
    public T? Data { get; init; }
    public string? Error { get; init; }
    public string? TraceId { get; init; }
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;

    public static ApiResponse<T> Ok(T data, string? traceId = null) =>
        new() { Success = true, Data = data, TraceId = traceId };

    public static ApiResponse<T> Fail(string error) =>
        new() { Success = false, Error = error };
}
