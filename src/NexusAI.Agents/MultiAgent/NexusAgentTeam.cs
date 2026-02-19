using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using NexusAI.Core.Abstractions;
using NexusAI.Core.Domain.Entities;

namespace NexusAI.Agents.MultiAgent;

/// <summary>
/// Orchestrates multiple specialized agents to collaborate on complex tasks.
/// Uses Microsoft Agent Framework's AgentGroup pattern with a Manager agent
/// routing to specialized agents based on task requirements.
/// </summary>
public sealed class NexusAgentTeam(
    IAgentFactory agentFactory,
    IAgentRegistry agentRegistry,
    IToolRegistry toolRegistry,
    IKnowledgeService knowledgeService,
    ILogger<NexusAgentTeam> logger)
{
    /// <summary>
    /// Routes a request to the most appropriate specialized agent using the Manager.
    /// </summary>
    public async Task<string> RunWithManagerAsync(
        string userInput,
        string? sessionId = null,
        CancellationToken ct = default)
    {
        logger.LogInformation("Starting multi-agent collaboration for: {Input}", userInput[..Math.Min(80, userInput.Length)]);

        // Determine which agents to involve based on intent analysis
        var intendedAgents = await AnalyzeIntentAsync(userInput, ct);

        if (intendedAgents.Count == 0)
        {
            // Fall back to orchestrator
            var nexus = await agentFactory.CreateAsync("nexus", ct);
            var response = await nexus.RunAsync(new ChatMessage(ChatRole.User, userInput), ct);
            return response.Text ?? string.Empty;
        }

        // If single agent, use directly
        if (intendedAgents.Count == 1)
        {
            return await RunSingleAgentAsync(intendedAgents[0], userInput, ct);
        }

        // Multi-agent collaboration
        return await RunCollaborativeSessionAsync(userInput, intendedAgents, ct);
    }

    /// <summary>
    /// Streams a multi-agent collaborative response.
    /// </summary>
    public async IAsyncEnumerable<string> StreamWithManagerAsync(
        string userInput,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var intendedAgents = await AnalyzeIntentAsync(userInput, ct);
        var agentToUse = intendedAgents.FirstOrDefault() ?? "nexus";

        var agentDef = agentRegistry.Get(agentToUse);
        var tools = agentDef is not null
            ? toolRegistry.GetAITools(agentDef.Tools).ToList()
            : [];

        var agent = tools.Count > 0
            ? await agentFactory.CreateWithToolsAsync(agentToUse, tools, ct)
            : await agentFactory.CreateAsync(agentToUse, ct);

        await foreach (var chunk in agent.RunStreamingAsync(userInput, ct))
        {
            if (!string.IsNullOrEmpty(chunk))
                yield return chunk;
        }
    }

    /// <summary>
    /// Runs a sequential workflow where each agent's output feeds the next.
    /// </summary>
    public async Task<WorkflowExecution> RunSequentialWorkflowAsync(
        string workflowName,
        List<WorkflowAgentStep> steps,
        string initialInput,
        CancellationToken ct = default)
    {
        var execution = new WorkflowExecution
        {
            WorkflowName = workflowName,
            Input = initialInput,
            Status = "running"
        };

        logger.LogInformation("Starting sequential workflow '{Name}' with {Count} steps", workflowName, steps.Count);

        var currentInput = initialInput;

        try
        {
            foreach (var (step, index) in steps.Select((s, i) => (s, i)))
            {
                if (ct.IsCancellationRequested) break;

                var workflowStep = new WorkflowStep
                {
                    Index = index,
                    Name = step.StepName,
                    AgentName = step.AgentName,
                    Status = "running",
                    Input = currentInput,
                    StartedAt = DateTime.UtcNow,
                    ExecutionId = execution.Id
                };

                execution.Steps.Add(workflowStep);

                try
                {
                    logger.LogDebug("Workflow step {Index}/{Total}: {Agent}", index + 1, steps.Count, step.AgentName);

                    var agentDef = agentRegistry.Get(step.AgentName);
                    var tools = agentDef is not null
                        ? toolRegistry.GetAITools(agentDef.Tools).ToList()
                        : [];

                    var agent = tools.Count > 0
                        ? await agentFactory.CreateWithToolsAsync(step.AgentName, tools, ct)
                        : await agentFactory.CreateAsync(step.AgentName, ct);

                    // Inject step-specific context
                    var stepPrompt = step.PromptTemplate is not null
                        ? step.PromptTemplate.Replace("{input}", currentInput)
                        : currentInput;

                    var response = await agent.RunAsync(new ChatMessage(ChatRole.User, stepPrompt), ct);
                    var output = response.Text ?? string.Empty;

                    workflowStep.Output = output;
                    workflowStep.Status = "completed";
                    workflowStep.CompletedAt = DateTime.UtcNow;

                    // Pass output to next step
                    currentInput = step.PassOutputToNext ? output : currentInput;
                }
                catch (Exception ex)
                {
                    workflowStep.Status = "failed";
                    workflowStep.Output = $"Error: {ex.Message}";
                    workflowStep.CompletedAt = DateTime.UtcNow;

                    if (!step.ContinueOnError)
                    {
                        execution.Status = "failed";
                        execution.Error = $"Step '{step.StepName}' failed: {ex.Message}";
                        execution.CompletedAt = DateTime.UtcNow;
                        return execution;
                    }
                }
            }

            execution.Output = currentInput;
            execution.Status = "completed";
            execution.CompletedAt = DateTime.UtcNow;

            logger.LogInformation("Workflow '{Name}' completed successfully in {Duration:F1}s",
                workflowName,
                (execution.CompletedAt.Value - execution.StartedAt).TotalSeconds);
        }
        catch (OperationCanceledException)
        {
            execution.Status = "cancelled";
            execution.CompletedAt = DateTime.UtcNow;
        }

        return execution;
    }

    // ─── Private helpers ──────────────────────────────────────────────────

    private async Task<List<string>> AnalyzeIntentAsync(string input, CancellationToken ct)
    {
        // Simple keyword-based routing (can be replaced with LLM-based routing)
        var lower = input.ToLowerInvariant();
        var agents = new List<string>();

        if (lower.Contains("process") || lower.Contains("cpu") || lower.Contains("memory") ||
            lower.Contains("kill") || lower.Contains("system") || lower.Contains("disk"))
        {
            agents.Add("sysadmin");
        }

        if (lower.Contains("git") || lower.Contains("commit") || lower.Contains("diff") ||
            lower.Contains("branch") || lower.Contains("file") || lower.Contains("code"))
        {
            agents.Add("developer");
        }

        if (lower.Contains("sql") || lower.Contains("database") || lower.Contains("table") ||
            lower.Contains("query") || lower.Contains("schema") || lower.Contains("data"))
        {
            agents.Add("dataanalyst");
        }

        if (lower.Contains("search") || lower.Contains("find") || lower.Contains("knowledge") ||
            lower.Contains("document") || lower.Contains("research"))
        {
            agents.Add("researcher");
        }

        return agents.Count > 0 ? agents : ["nexus"];
    }

    private async Task<string> RunSingleAgentAsync(string agentName, string input, CancellationToken ct)
    {
        var agentDef = agentRegistry.Get(agentName);
        var tools = agentDef is not null
            ? toolRegistry.GetAITools(agentDef.Tools).ToList()
            : [];

        var agent = tools.Count > 0
            ? await agentFactory.CreateWithToolsAsync(agentName, tools, ct)
            : await agentFactory.CreateAsync(agentName, ct);

        var response = await agent.RunAsync(new ChatMessage(ChatRole.User, input), ct);
        return response.Text ?? string.Empty;
    }

    private async Task<string> RunCollaborativeSessionAsync(
        string userInput,
        List<string> agentNames,
        CancellationToken ct)
    {
        var results = new Dictionary<string, string>();
        var tasks = new List<Task>();

        // Run specialized agents in parallel when possible
        foreach (var agentName in agentNames)
        {
            var name = agentName;
            tasks.Add(Task.Run(async () =>
            {
                var result = await RunSingleAgentAsync(name, userInput, ct);
                lock (results)
                {
                    results[name] = result;
                }
            }, ct));
        }

        await Task.WhenAll(tasks);

        // Synthesize results with the orchestrator
        var sb = new StringBuilder();
        sb.AppendLine("Multiple specialized agents have provided the following analysis:");
        sb.AppendLine();

        foreach (var (agentName, result) in results)
        {
            sb.AppendLine($"## {agentName.ToUpperInvariant()} Analysis:");
            sb.AppendLine(result);
            sb.AppendLine();
        }

        sb.AppendLine($"Original Request: {userInput}");
        sb.AppendLine("Please synthesize the above analyses into a comprehensive response.");

        var orchestrator = await agentFactory.CreateAsync("nexus", ct);
        var synthesis = await orchestrator.RunAsync(new ChatMessage(ChatRole.User, sb.ToString()), ct);
        return synthesis.Text ?? string.Join("\n\n", results.Values);
    }
}

/// <summary>
/// Defines a step in a sequential multi-agent workflow.
/// </summary>
public sealed class WorkflowAgentStep
{
    public string StepName { get; set; } = string.Empty;
    public string AgentName { get; set; } = string.Empty;
    public string? PromptTemplate { get; set; }
    public bool PassOutputToNext { get; set; } = true;
    public bool ContinueOnError { get; set; }
    public Dictionary<string, string> Parameters { get; set; } = [];
}

/// <summary>
/// Termination strategy for multi-agent group chats.
/// Terminates when keywords are detected or max iterations reached.
/// </summary>
public sealed class KeywordTerminationStrategy(IEnumerable<string> terminationKeywords, int maxIterations = 10)
{
    private readonly HashSet<string> _keywords = new(terminationKeywords, StringComparer.OrdinalIgnoreCase);
    private int _iterationCount;

    public bool ShouldTerminate(string agentResponse)
    {
        _iterationCount++;

        if (_iterationCount >= maxIterations) return true;

        return _keywords.Any(kw => agentResponse.Contains(kw, StringComparison.OrdinalIgnoreCase));
    }

    public void Reset() => _iterationCount = 0;
}
