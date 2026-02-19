using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NexusAI.Core.Abstractions;
using NexusAI.Core.Common;
using NexusAI.Core.Domain.Entities;

namespace NexusAI.Infrastructure.Agents;

/// <summary>
/// Registry for agent definitions. Thread-safe, singleton.
/// </summary>
public sealed class InMemoryAgentRegistry : IAgentRegistry
{
    private readonly Dictionary<string, AgentDefinition> _agents = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();

    public void Register(AgentDefinition definition)
    {
        lock (_lock)
        {
            _agents[definition.Name] = definition;
        }
    }

    public AgentDefinition? Get(string name)
    {
        lock (_lock)
        {
            return _agents.GetValueOrDefault(name);
        }
    }

    public IEnumerable<AgentDefinition> GetAll()
    {
        lock (_lock)
        {
            return [.. _agents.Values];
        }
    }

    public bool Exists(string name)
    {
        lock (_lock)
        {
            return _agents.ContainsKey(name);
        }
    }
}

/// <summary>
/// Factory that creates Microsoft Agent Framework AIAgent instances
/// backed by Ollama via IChatClient.
/// </summary>
public sealed class OllamaAgentFactory(
    IAgentRegistry registry,
    IToolRegistry toolRegistry,
    IChatClient chatClient,
    IOptions<AgentFrameworkOptions> fwOptions,
    ILogger<OllamaAgentFactory> logger) : IAgentFactory
{
    private readonly AgentFrameworkOptions _fwOpts = fwOptions.Value;

    /// <inheritdoc/>
    public Task<AIAgent> CreateAsync(string agentName, CancellationToken ct = default)
    {
        var definition = registry.Get(agentName)
            ?? throw new InvalidOperationException($"Agent '{agentName}' is not registered.");

        logger.LogDebug("Creating agent '{Name}' with model '{Model}'", definition.Name, definition.ModelId);

        var agent = chatClient.AsAIAgent(
            name: definition.Name,
            instructions: definition.Instructions);

        return Task.FromResult(agent);
    }

    /// <inheritdoc/>
    public Task<AIAgent> CreateWithToolsAsync(
        string agentName,
        IEnumerable<AITool> tools,
        CancellationToken ct = default)
    {
        var definition = registry.Get(agentName)
            ?? throw new InvalidOperationException($"Agent '{agentName}' is not registered.");

        logger.LogDebug("Creating agent '{Name}' with {ToolCount} tools", definition.Name, tools.Count());

        var agent = chatClient.AsAIAgent(
            name: definition.Name,
            instructions: definition.Instructions,
            tools: [.. tools]);

        return Task.FromResult(agent);
    }
}

/// <summary>
/// High-level service for running agent interactions.
/// Handles session memory, RAG context injection, security filtering, and streaming.
/// </summary>
public sealed class AgentOrchestrationService(
    IAgentFactory agentFactory,
    IAgentRegistry registry,
    IToolRegistry toolRegistry,
    ISessionMemory sessionMemory,
    IKnowledgeService knowledgeService,
    ISecurityFilter securityFilter,
    IOptions<AgentFrameworkOptions> fwOptions,
    ILogger<AgentOrchestrationService> logger) : IAgentService
{
    private readonly AgentFrameworkOptions _fwOpts = fwOptions.Value;

    /// <inheritdoc/>
    public async Task<string> RunAsync(
        string agentName,
        string userInput,
        string? sessionId = null,
        CancellationToken ct = default)
    {
        // Security check
        var securityResult = await securityFilter.ValidateInputAsync(userInput, ct: ct);
        if (!securityResult.IsAllowed)
        {
            logger.LogWarning("Input blocked by security filter: {Reason}", securityResult.BlockReason);
            return $"I cannot process this request: {securityResult.BlockReason}";
        }

        var sanitizedInput = securityResult.SanitizedContent ?? userInput;
        var definition = registry.Get(agentName);

        // Build augmented prompt with RAG context
        var augmentedInput = definition?.Capabilities.CanAccessRAG is true
            ? await BuildAugmentedPromptAsync(sanitizedInput, ct)
            : sanitizedInput;

        // Get conversation history for multi-turn context
        var history = sessionId is not null
            ? await sessionMemory.GetHistoryAsync(sessionId, ct: ct)
            : [];

        // Build the tools list for this agent
        var agentTools = definition is not null
            ? toolRegistry.GetAITools(definition.Tools).ToList()
            : [];

        // Create agent instance
        var agent = agentTools.Count > 0
            ? await agentFactory.CreateWithToolsAsync(agentName, agentTools, ct)
            : await agentFactory.CreateAsync(agentName, ct);

        // Build conversation messages
        var messages = BuildMessages(history, augmentedInput);

        logger.LogDebug("Running agent '{Name}' with {HistoryCount} history messages", agentName, history.Count);

        var response = await agent.RunAsync(new ChatMessage(ChatRole.User, augmentedInput), ct);
        var responseText = response.Text ?? string.Empty;

        // Store to session memory
        if (sessionId is not null)
        {
            await sessionMemory.AddMessageAsync(sessionId, new Core.Domain.Entities.ChatMessage
            {
                SessionId = Guid.Parse(sessionId),
                Role = "user",
                Content = sanitizedInput,
                AgentName = agentName
            }, ct);

            await sessionMemory.AddMessageAsync(sessionId, new Core.Domain.Entities.ChatMessage
            {
                SessionId = Guid.Parse(sessionId),
                Role = "assistant",
                Content = responseText,
                AgentName = agentName
            }, ct);
        }

        return responseText;
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<string> RunStreamingAsync(
        string agentName,
        string userInput,
        string? sessionId = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var securityResult = await securityFilter.ValidateInputAsync(userInput, ct: ct);
        if (!securityResult.IsAllowed)
        {
            yield return $"I cannot process this request: {securityResult.BlockReason}";
            yield break;
        }

        var sanitizedInput = securityResult.SanitizedContent ?? userInput;
        var definition = registry.Get(agentName);

        var augmentedInput = definition?.Capabilities.CanAccessRAG is true
            ? await BuildAugmentedPromptAsync(sanitizedInput, ct)
            : sanitizedInput;

        var agentTools = definition is not null
            ? toolRegistry.GetAITools(definition.Tools).ToList()
            : [];

        var agent = agentTools.Count > 0
            ? await agentFactory.CreateWithToolsAsync(agentName, agentTools, ct)
            : await agentFactory.CreateAsync(agentName, ct);

        var fullResponse = new System.Text.StringBuilder();

        await foreach (var chunk in agent.RunStreamingAsync(augmentedInput, ct))
        {
            if (!string.IsNullOrEmpty(chunk))
            {
                fullResponse.Append(chunk);
                yield return chunk;
            }
        }

        // Store completed response to session memory
        if (sessionId is not null && fullResponse.Length > 0)
        {
            await sessionMemory.AddMessageAsync(sessionId, new Core.Domain.Entities.ChatMessage
            {
                SessionId = Guid.Parse(sessionId),
                Role = "user",
                Content = sanitizedInput
            }, ct);

            await sessionMemory.AddMessageAsync(sessionId, new Core.Domain.Entities.ChatMessage
            {
                SessionId = Guid.Parse(sessionId),
                Role = "assistant",
                Content = fullResponse.ToString(),
                AgentName = agentName
            }, ct);
        }
    }

    /// <inheritdoc/>
    public async Task<string> RunWithToolsAsync(
        string agentName,
        string userInput,
        IEnumerable<AITool> tools,
        CancellationToken ct = default)
    {
        var agent = await agentFactory.CreateWithToolsAsync(agentName, tools, ct);
        var response = await agent.RunAsync(new ChatMessage(ChatRole.User, userInput), ct);
        return response.Text ?? string.Empty;
    }

    // ─── Private helpers ──────────────────────────────────────────────────

    private async Task<string> BuildAugmentedPromptAsync(string userInput, CancellationToken ct)
    {
        try
        {
            var context = await knowledgeService.BuildContextAsync(userInput, topK: 5, ct: ct);
            if (string.IsNullOrWhiteSpace(context)) return userInput;

            return $"""
                {context}

                User Question: {userInput}
                """;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "RAG context retrieval failed, proceeding without context.");
            return userInput;
        }
    }

    private static List<ChatMessage> BuildMessages(List<Core.Domain.Entities.ChatMessage> history, string currentInput)
    {
        var messages = history.Select(h => new ChatMessage(
            h.Role == "user" ? ChatRole.User : ChatRole.Assistant,
            h.Content)).ToList();

        messages.Add(new ChatMessage(ChatRole.User, currentInput));
        return messages;
    }
}
