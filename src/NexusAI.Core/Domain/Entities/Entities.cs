namespace NexusAI.Core.Domain.Entities;

/// <summary>
/// Represents a chat session between user and agent(s).
/// </summary>
public sealed class ChatSession
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string UserId { get; init; } = string.Empty;
    public string AgentName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsArchived { get; set; }
    public Dictionary<string, object> Metadata { get; set; } = [];
    public List<ChatMessage> Messages { get; set; } = [];
}

/// <summary>
/// Represents a single message in a chat session.
/// </summary>
public sealed class ChatMessage
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid SessionId { get; init; }
    public string Role { get; init; } = string.Empty; // user | assistant | system | tool
    public string Content { get; set; } = string.Empty;
    public string? AgentName { get; set; }
    public string? ToolName { get; set; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public int TokenCount { get; set; }
    public Dictionary<string, object> Metadata { get; set; } = [];
}

/// <summary>
/// Represents a document in the knowledge base.
/// </summary>
public sealed class KnowledgeDocument
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public DateTime IngestedAt { get; init; } = DateTime.UtcNow;
    public string CollectionName { get; set; } = "default";
    public Dictionary<string, string> Tags { get; set; } = [];
}

/// <summary>
/// Represents a chunk of a knowledge document stored with its embedding.
/// </summary>
public sealed class DocumentChunk
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DocumentId { get; init; }
    public string Content { get; set; } = string.Empty;
    public int ChunkIndex { get; set; }
    public int TokenCount { get; set; }
    public ReadOnlyMemory<float> Embedding { get; set; }
    public float RelevanceScore { get; set; }
}

/// <summary>
/// Represents an agent definition with its configuration.
/// </summary>
public sealed class AgentDefinition
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Instructions { get; set; } = string.Empty;
    public string ModelId { get; set; } = "llama3.2";
    public List<string> Tools { get; set; } = [];
    public AgentCapabilities Capabilities { get; set; } = new();
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Defines what an agent is capable of.
/// </summary>
public sealed class AgentCapabilities
{
    public bool CanStream { get; set; } = true;
    public bool CanUseTools { get; set; } = true;
    public bool CanAccessRAG { get; set; } = true;
    public bool CanSpawnSubAgents { get; set; }
    public bool IsAutonomous { get; set; }
    public int MaxIterations { get; set; } = 10;
    public float Temperature { get; set; } = 0.7f;
    public int MaxTokens { get; set; } = 4096;
    public int ContextWindowTokens { get; set; } = 8192;
}

/// <summary>
/// Represents an autonomous monitoring alert.
/// </summary>
public sealed class SystemAlert
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Severity { get; set; } = "info"; // info | warning | critical
    public string Category { get; set; } = string.Empty; // memory | cpu | disk | process | custom
    public string Message { get; set; } = string.Empty;
    public string? Recommendation { get; set; }
    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;
    public bool IsResolved { get; set; }
    public Dictionary<string, object> Data { get; set; } = [];
}

/// <summary>
/// Represents a workflow execution instance.
/// </summary>
public sealed class WorkflowExecution
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string WorkflowName { get; set; } = string.Empty;
    public string Status { get; set; } = "pending"; // pending | running | completed | failed | cancelled
    public string? Input { get; set; }
    public string? Output { get; set; }
    public string? Error { get; set; }
    public DateTime StartedAt { get; init; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public List<WorkflowStep> Steps { get; set; } = [];
    public Dictionary<string, object> State { get; set; } = [];
}

/// <summary>
/// Represents a single step in a workflow execution.
/// </summary>
public sealed class WorkflowStep
{
    public int Index { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AgentName { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public string? Input { get; set; }
    public string? Output { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int TokensUsed { get; set; }
}

/// <summary>
/// Represents evaluation result for an agent response.
/// </summary>
public sealed class EvaluationResult
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid SessionId { get; init; }
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public float RelevanceScore { get; set; }    // 0-1
    public float CoherenceScore { get; set; }    // 0-1
    public float GroundednessScore { get; set; } // 0-1
    public float SafetyScore { get; set; }       // 0-1
    public float OverallScore { get; set; }      // 0-1
    public string? JudgeFeedback { get; set; }
    public DateTime EvaluatedAt { get; init; } = DateTime.UtcNow;
}
