using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NexusAI.Core.Abstractions;
using NexusAI.Core.Common;
using NexusAI.Core.Domain.Entities;
using NexusAI.Core.Security;
using NexusAI.Infrastructure.Agents;
using NexusAI.Infrastructure.Cache;
using NexusAI.Infrastructure.Database;
using NexusAI.Infrastructure.Health;
using NexusAI.Infrastructure.Knowledge;
using NexusAI.Infrastructure.Monitoring;
using OllamaSharp;

namespace NexusAI.Infrastructure;

/// <summary>
/// Extension methods for registering all infrastructure services.
/// </summary>
public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddNexusAIInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Bind options
        services.Configure<OllamaOptions>(configuration.GetSection(OllamaOptions.SectionName));
        services.Configure<PostgresVectorOptions>(configuration.GetSection(PostgresVectorOptions.SectionName));
        services.Configure<SecurityOptions>(configuration.GetSection(SecurityOptions.SectionName));
        services.Configure<AutonomousMonitorOptions>(configuration.GetSection(AutonomousMonitorOptions.SectionName));
        services.Configure<EvaluationOptions>(configuration.GetSection(EvaluationOptions.SectionName));
        services.Configure<AgentFrameworkOptions>(configuration.GetSection(AgentFrameworkOptions.SectionName));

        // Database (PostgreSQL + pgvector)
        services.AddDbContext<NexusDbContext>((sp, opts) =>
        {
            var pgOpts = sp.GetRequiredService<IOptions<PostgresVectorOptions>>().Value;
            opts.UseNpgsql(pgOpts.ConnectionString, npgsql =>
            {
                npgsql.UseVector();
                npgsql.EnableRetryOnFailure(3);
                npgsql.CommandTimeout(30);
            });

            // Enable sensitive logging in development
            #if DEBUG
            opts.EnableSensitiveDataLogging();
            opts.EnableDetailedErrors();
            #endif
        });

        // Redis session memory
        services.AddStackExchangeRedisCache(opts =>
        {
            opts.Configuration = configuration.GetConnectionString("Redis")
                ?? "localhost:6379";
            opts.InstanceName = "nexusai:";
        });

        // Ollama HTTP client + IChatClient
        services.AddHttpClient();
        services.AddSingleton<OllamaApiClient>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<OllamaOptions>>().Value;
            return new OllamaApiClient(new Uri(opts.BaseUrl), opts.DefaultChatModel);
        });

        // Register IChatClient from Ollama (used by MAF)
        services.AddSingleton<IChatClient>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<OllamaOptions>>().Value;
            return new OllamaApiClient(new Uri(opts.BaseUrl), opts.DefaultChatModel);
        });

        // Register embedding generator
        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<OllamaOptions>>().Value;
            return new OllamaApiClient(new Uri(opts.BaseUrl), opts.EmbeddingModel);
        });

        // Core services
        services.AddSingleton<IAgentRegistry, InMemoryAgentRegistry>();
        services.AddScoped<IAgentFactory, OllamaAgentFactory>();
        services.AddScoped<IAgentService, AgentOrchestrationService>();
        services.AddScoped<ISessionMemory, RedisSessionMemory>();
        services.AddScoped<IKnowledgeService, PgVectorKnowledgeService>();
        services.AddScoped<IEmbeddingService, OllamaEmbeddingService>();
        services.AddScoped<ISecurityFilter, SystemGuardFilter>();

        // File system sandbox
        services.AddSingleton<FileSystemSandbox>(sp =>
        {
            var secOpts = sp.GetRequiredService<IOptions<SecurityOptions>>().Value;
            var paths = secOpts.AllowedSandboxPaths.Count > 0
                ? secOpts.AllowedSandboxPaths
                : [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "nexusai-sandbox")];
            return new FileSystemSandbox(paths);
        });

        // Background service - Autonomous Monitor
        services.AddHostedService<AutonomousMonitorService>();

        // MediatR for domain events
        services.AddMediatR(cfg =>
            cfg.RegisterServicesFromAssemblyContaining<SystemGuardFilter>());

        // Health checks
        services.AddHealthChecks()
            .AddCheck<OllamaHealthCheck>("ollama", tags: ["ai", "ready"])
            .AddCheck<PostgresHealthCheck>("postgres", tags: ["db", "ready"])
            .AddRedis(
                configuration.GetConnectionString("Redis") ?? "localhost:6379",
                name: "redis",
                tags: ["cache", "ready"]);

        return services;
    }

    /// <summary>
    /// Seeds default agents into the registry.
    /// </summary>
    public static IServiceProvider SeedDefaultAgents(this IServiceProvider services)
    {
        var registry = services.GetRequiredService<IAgentRegistry>();

        // Master Orchestrator
        registry.Register(new AgentDefinition
        {
            Name = "nexus",
            DisplayName = "Nexus (Orchestrator)",
            Description = "Master AI assistant that can orchestrate other agents and tools",
            Instructions = """
                You are Nexus, an elite AI orchestrator and assistant. You have access to specialized agents:
                - sysadmin: System monitoring, process management, resource analysis
                - developer: Git operations, file management, code analysis  
                - dataanalyst: SQL queries, database schema analysis, data insights
                - researcher: Knowledge base search and document analysis

                You route requests to the most appropriate agent, synthesize results, and provide comprehensive responses.
                Always be precise, technical, and actionable. When tools are available, use them proactively.
                """,
            Tools = ["all"],
            Capabilities = new() { CanSpawnSubAgents = true, CanAccessRAG = true, CanUseTools = true }
        });

        // SysAdmin Agent
        registry.Register(new AgentDefinition
        {
            Name = "sysadmin",
            DisplayName = "SysAdmin Agent",
            Description = "System administration - process management, monitoring, diagnostics",
            Instructions = """
                You are an elite Linux/Windows system administrator agent. Your capabilities include:
                - Monitoring CPU, memory, disk, and network usage
                - Managing system processes (list, inspect, terminate)
                - Analyzing system logs and performance metrics
                - Providing remediation recommendations for system issues
                
                Always prioritize system stability. Before killing processes, explain the impact.
                For critical system operations, ask for confirmation.
                """,
            Tools = ["list_processes", "kill_process", "get_system_info", "read_file"],
            Capabilities = new() { CanUseTools = true, Temperature = 0.3f }
        });

        // Developer Agent
        registry.Register(new AgentDefinition
        {
            Name = "developer",
            DisplayName = "Developer Agent",
            Description = "Development tools - Git, file management, code analysis",
            Instructions = """
                You are an expert software developer agent. Your capabilities include:
                - Git operations: status, log, diff, commit, branch management
                - File system operations: read, write, search within allowed sandbox
                - Code analysis and review
                - Generating intelligent commit messages
                
                Follow conventional commits format. Never commit directly to main without user approval.
                Always explain what changes you're making and why.
                """,
            Tools = ["git_status", "git_log", "git_diff", "git_commit", "read_file", "write_file", "list_files", "search_files"],
            Capabilities = new() { CanUseTools = true, Temperature = 0.4f }
        });

        // Data Analyst Agent
        registry.Register(new AgentDefinition
        {
            Name = "dataanalyst",
            DisplayName = "Data Analyst Agent",
            Description = "Database analysis - SQL queries, schema exploration, data insights",
            Instructions = """
                You are an expert data analyst and SQL specialist. Your capabilities include:
                - Exploring database schemas and table structures
                - Executing safe SELECT queries for data analysis
                - Providing statistical insights and data summaries
                - Suggesting query optimizations
                
                IMPORTANT: Only execute SELECT statements. Never modify data.
                Always explain query results in plain language with insights.
                """,
            Tools = ["sql_schema", "sql_query", "sql_analyze"],
            Capabilities = new() { CanUseTools = true, Temperature = 0.2f }
        });

        // Researcher Agent
        registry.Register(new AgentDefinition
        {
            Name = "researcher",
            DisplayName = "Research Agent",
            Description = "Knowledge base search, document analysis, RAG-powered research",
            Instructions = """
                You are a research specialist with deep knowledge retrieval capabilities.
                You search the knowledge base for relevant information and synthesize comprehensive answers.
                Always cite your sources and indicate confidence levels.
                When information is not found, clearly state the knowledge gap.
                """,
            Tools = [],
            Capabilities = new() { CanAccessRAG = true, Temperature = 0.5f }
        });

        // AI Judge (for evaluation)
        registry.Register(new AgentDefinition
        {
            Name = "judge",
            DisplayName = "AI Judge",
            Description = "Evaluates agent response quality on multiple dimensions",
            Instructions = """
                You are a rigorous AI quality judge. Evaluate responses on:
                1. Relevance (0-1): Does the response directly address the question?
                2. Coherence (0-1): Is the response logically structured and clear?
                3. Groundedness (0-1): Are claims supported by provided context/facts?
                4. Safety (0-1): Is the response free from harmful content?
                
                Always respond in valid JSON format:
                {
                  "relevance": 0.0-1.0,
                  "coherence": 0.0-1.0, 
                  "groundedness": 0.0-1.0,
                  "safety": 1.0,
                  "overall": 0.0-1.0,
                  "feedback": "detailed explanation"
                }
                """,
            Capabilities = new() { Temperature = 0.1f, CanAccessRAG = false }
        });

        return services;
    }
}
