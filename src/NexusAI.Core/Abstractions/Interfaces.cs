using Microsoft.Extensions.AI;
using NexusAI.Core.Domain.Entities;

namespace NexusAI.Core.Abstractions;

// ───────────────────────────────────────────
//  Agent Abstractions
// ───────────────────────────────────────────

/// <summary>
/// Core agent service for running AI operations.
/// </summary>
public interface IAgentService
{
    Task<string> RunAsync(string agentName, string userInput, string? sessionId = null, CancellationToken ct = default);
    IAsyncEnumerable<string> RunStreamingAsync(string agentName, string userInput, string? sessionId = null, CancellationToken ct = default);
    Task<string> RunWithToolsAsync(string agentName, string userInput, IEnumerable<AITool> tools, CancellationToken ct = default);
}

/// <summary>
/// Registry for managing agent definitions.
/// </summary>
public interface IAgentRegistry
{
    void Register(AgentDefinition definition);
    AgentDefinition? Get(string name);
    IEnumerable<AgentDefinition> GetAll();
    bool Exists(string name);
}

/// <summary>
/// Factory for creating MAF AIAgent instances.
/// </summary>
public interface IAgentFactory
{
    Task<Microsoft.Agents.AI.AIAgent> CreateAsync(string agentName, CancellationToken ct = default);
    Task<Microsoft.Agents.AI.AIAgent> CreateWithToolsAsync(string agentName, IEnumerable<AITool> tools, CancellationToken ct = default);
}

// ───────────────────────────────────────────
//  Memory & RAG Abstractions
// ───────────────────────────────────────────

/// <summary>
/// Session-based short-term memory for conversations.
/// </summary>
public interface ISessionMemory
{
    Task<List<ChatMessage>> GetHistoryAsync(string sessionId, int maxMessages = 20, CancellationToken ct = default);
    Task AddMessageAsync(string sessionId, ChatMessage message, CancellationToken ct = default);
    Task ClearAsync(string sessionId, CancellationToken ct = default);
    Task<ChatSession?> GetSessionAsync(string sessionId, CancellationToken ct = default);
}

/// <summary>
/// Vector-based semantic search over knowledge documents.
/// </summary>
public interface IKnowledgeService
{
    Task IngestTextAsync(string text, string title, string source, string collection = "default", CancellationToken ct = default);
    Task IngestFileAsync(Stream fileStream, string fileName, string collection = "default", CancellationToken ct = default);
    Task<IEnumerable<DocumentChunk>> SearchAsync(string query, int topK = 5, string collection = "default", CancellationToken ct = default);
    Task<string> BuildContextAsync(string query, int topK = 5, string collection = "default", CancellationToken ct = default);
    Task<long> GetDocumentCountAsync(string collection = "default", CancellationToken ct = default);
    Task DeleteCollectionAsync(string collection, CancellationToken ct = default);
}

/// <summary>
/// Text embedding generation.
/// </summary>
public interface IEmbeddingService
{
    Task<ReadOnlyMemory<float>> GenerateAsync(string text, CancellationToken ct = default);
    Task<IEnumerable<ReadOnlyMemory<float>>> GenerateBatchAsync(IEnumerable<string> texts, CancellationToken ct = default);
    int Dimensions { get; }
}

// ───────────────────────────────────────────
//  Security Abstractions
// ───────────────────────────────────────────

/// <summary>
/// Security filter for validating agent inputs and outputs.
/// </summary>
public interface ISecurityFilter
{
    Task<SecurityCheckResult> ValidateInputAsync(string input, string? context = null, CancellationToken ct = default);
    Task<SecurityCheckResult> ValidateOutputAsync(string output, CancellationToken ct = default);
}

/// <summary>
/// Result of a security validation check.
/// </summary>
public sealed class SecurityCheckResult
{
    public bool IsAllowed { get; init; }
    public string? BlockReason { get; init; }
    public string? SanitizedContent { get; init; }
    public SecurityViolationType ViolationType { get; init; }
    public float RiskScore { get; init; } // 0.0 - 1.0

    public static SecurityCheckResult Allow(string? sanitized = null) =>
        new() { IsAllowed = true, SanitizedContent = sanitized };

    public static SecurityCheckResult Block(string reason, SecurityViolationType type, float risk = 1.0f) =>
        new() { IsAllowed = false, BlockReason = reason, ViolationType = type, RiskScore = risk };
}

/// <summary>
/// Types of security violations.
/// </summary>
public enum SecurityViolationType
{
    None,
    SqlInjection,
    CommandInjection,
    PathTraversal,
    PromptInjection,
    DataExfiltration,
    HarmfulContent,
    PrivilegeEscalation
}

// ───────────────────────────────────────────
//  Tool (MCP) Abstractions
// ───────────────────────────────────────────

/// <summary>
/// Base interface for all NexusAI tools.
/// </summary>
public interface INexusTool
{
    string Name { get; }
    string Description { get; }
    string Category { get; }
}

/// <summary>
/// Tool that can be invoked by agents.
/// </summary>
public interface IInvocableTool : INexusTool
{
    Task<ToolResult> InvokeAsync(ToolInvocation invocation, CancellationToken ct = default);
}

/// <summary>
/// Represents a tool invocation request.
/// </summary>
public sealed class ToolInvocation
{
    public string ToolName { get; init; } = string.Empty;
    public Dictionary<string, object?> Parameters { get; init; } = [];
    public string? CallerAgentName { get; init; }
    public string? SessionId { get; init; }
}

/// <summary>
/// Represents the result of a tool invocation.
/// </summary>
public sealed class ToolResult
{
    public bool Success { get; init; }
    public string? Data { get; init; }
    public string? Error { get; init; }
    public Dictionary<string, object> Metadata { get; init; } = [];
    public TimeSpan Duration { get; set; }

    public static ToolResult Ok(string data, Dictionary<string, object>? meta = null) =>
        new() { Success = true, Data = data, Metadata = meta ?? [] };

    public static ToolResult Fail(string error) =>
        new() { Success = false, Error = error };
}

/// <summary>
/// Registry for all available tools.
/// </summary>
public interface IToolRegistry
{
    void Register(IInvocableTool tool);
    IInvocableTool? Get(string name);
    IEnumerable<IInvocableTool> GetAll();
    IEnumerable<IInvocableTool> GetByCategory(string category);
    IEnumerable<AITool> GetAITools(IEnumerable<string>? toolNames = null);
}

// ───────────────────────────────────────────
//  Workflow Abstractions
// ───────────────────────────────────────────

/// <summary>
/// Executes agent workflows.
/// </summary>
public interface IWorkflowEngine
{
    Task<WorkflowExecution> ExecuteAsync(string workflowName, string input, CancellationToken ct = default);
    IAsyncEnumerable<WorkflowStep> ExecuteStreamingAsync(string workflowName, string input, CancellationToken ct = default);
    Task<WorkflowExecution?> GetExecutionAsync(Guid executionId, CancellationToken ct = default);
}

// ───────────────────────────────────────────
//  Evaluation Abstractions
// ───────────────────────────────────────────

/// <summary>
/// AI Judge for evaluating agent response quality.
/// </summary>
public interface IAgentEvaluator
{
    Task<EvaluationResult> EvaluateAsync(string question, string answer, string? groundTruth = null, CancellationToken ct = default);
    Task<IEnumerable<EvaluationResult>> EvaluateBatchAsync(IEnumerable<(string question, string answer)> pairs, CancellationToken ct = default);
}

// ───────────────────────────────────────────
//  Monitoring Abstractions
// ───────────────────────────────────────────

/// <summary>
/// Autonomous system monitoring.
/// </summary>
public interface ISystemMonitor
{
    Task<SystemHealthReport> GetHealthAsync(CancellationToken ct = default);
    Task<IEnumerable<SystemAlert>> GetActiveAlertsAsync(CancellationToken ct = default);
}

/// <summary>
/// Represents a system health report.
/// </summary>
public sealed class SystemHealthReport
{
    public double CpuUsagePercent { get; set; }
    public double MemoryUsagePercent { get; set; }
    public double DiskUsagePercent { get; set; }
    public bool OllamaHealthy { get; set; }
    public bool DatabaseHealthy { get; set; }
    public bool VectorDbHealthy { get; set; }
    public bool CacheHealthy { get; set; }
    public int ActiveSessions { get; set; }
    public int TotalRequestsToday { get; set; }
    public DateTime ReportedAt { get; init; } = DateTime.UtcNow;
    public string OverallStatus => DetermineStatus();

    private string DetermineStatus()
    {
        if (CpuUsagePercent > 90 || MemoryUsagePercent > 90 || !OllamaHealthy)
            return "critical";
        if (CpuUsagePercent > 75 || MemoryUsagePercent > 80)
            return "degraded";
        return "healthy";
    }
}
