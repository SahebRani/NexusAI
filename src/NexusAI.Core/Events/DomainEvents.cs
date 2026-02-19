using MediatR;
using NexusAI.Core.Domain.Entities;

namespace NexusAI.Core.Events;

// ───────────────────────────────────────────
//  Chat Events
// ───────────────────────────────────────────

/// <summary>Fired when a new chat session begins.</summary>
public sealed record ChatSessionStartedEvent(ChatSession Session) : INotification;

/// <summary>Fired when a chat session ends.</summary>
public sealed record ChatSessionEndedEvent(Guid SessionId, int TotalMessages, TimeSpan Duration) : INotification;

/// <summary>Fired when an agent produces a response.</summary>
public sealed record AgentResponseGeneratedEvent(
    string SessionId,
    string AgentName,
    string UserInput,
    string AgentOutput,
    int TokensUsed,
    TimeSpan Duration) : INotification;

// ───────────────────────────────────────────
//  Knowledge Events
// ───────────────────────────────────────────

/// <summary>Fired when a document is successfully ingested.</summary>
public sealed record DocumentIngestedEvent(KnowledgeDocument Document, int ChunkCount) : INotification;

/// <summary>Fired when a semantic search is performed.</summary>
public sealed record KnowledgeSearchedEvent(string Query, int ResultCount, string Collection) : INotification;

// ───────────────────────────────────────────
//  Agent Events
// ───────────────────────────────────────────

/// <summary>Fired when an agent invokes a tool.</summary>
public sealed record ToolInvokedEvent(string AgentName, string ToolName, bool Success, TimeSpan Duration) : INotification;

/// <summary>Fired when a multi-agent workflow completes.</summary>
public sealed record WorkflowCompletedEvent(WorkflowExecution Execution) : INotification;

// ───────────────────────────────────────────
//  System Events
// ───────────────────────────────────────────

/// <summary>Fired when the autonomous monitor detects an issue.</summary>
public sealed record SystemAlertRaisedEvent(SystemAlert Alert) : INotification;

/// <summary>Fired when an agent evaluation is complete.</summary>
public sealed record EvaluationCompletedEvent(EvaluationResult Result) : INotification;
