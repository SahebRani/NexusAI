using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using NexusAI.Core.Abstractions;
using NexusAI.Toolbox.Database;
using NexusAI.Toolbox.FileSystem;
using NexusAI.Toolbox.Git;
using NexusAI.Toolbox.SysAdmin;
using NexusAI.Toolbox.TimeDate;

namespace NexusAI.Toolbox;

/// <summary>
/// Registry that holds all available tools and exposes them as MAF AITool instances.
/// </summary>
public sealed class NexusToolRegistry(IServiceProvider services) : IToolRegistry
{
    private readonly Dictionary<string, IInvocableTool> _tools = new(StringComparer.OrdinalIgnoreCase);

    public void Register(IInvocableTool tool)
    {
        _tools[tool.Name] = tool;
    }

    public IInvocableTool? Get(string name) =>
        _tools.GetValueOrDefault(name);

    public IEnumerable<IInvocableTool> GetAll() =>
        _tools.Values;

    public IEnumerable<IInvocableTool> GetByCategory(string category) =>
        _tools.Values.Where(t => t.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Returns AITool instances compatible with Microsoft Agent Framework.
    /// Uses reflection on [AIFunction] attributed methods.
    /// </summary>
    public IEnumerable<AITool> GetAITools(IEnumerable<string>? toolNames = null)
    {
        var tools = new List<AITool>();

        // SysAdmin tools
        var sysAdmin = services.GetRequiredService<SysAdminTools>();
        tools.AddRange(AIFunctionFactory.Create(SysAdminTools.ListProcesses).AsEnumerable<AITool>());
        tools.Add(AIFunctionFactory.Create(SysAdminTools.KillProcess));
        tools.Add(AIFunctionFactory.Create(SysAdminTools.GetSystemInfo));
        tools.Add(AIFunctionFactory.Create(SysAdminTools.GetTopProcesses));

        // Git tools
        tools.Add(AIFunctionFactory.Create(GitTools.GetGitStatus));
        tools.Add(AIFunctionFactory.Create(GitTools.GetGitLog));
        tools.Add(AIFunctionFactory.Create(GitTools.GetGitDiff));
        tools.Add(AIFunctionFactory.Create(GitTools.CreateCommit));
        tools.Add(AIFunctionFactory.Create(GitTools.ListBranches));

        // FileSystem tools (need instance for sandbox)
        var fs = services.GetRequiredService<FileSystemTools>();
        tools.Add(AIFunctionFactory.Create(fs.ReadFile));
        tools.Add(AIFunctionFactory.Create(fs.WriteFile));
        tools.Add(AIFunctionFactory.Create(fs.ListFiles));
        tools.Add(AIFunctionFactory.Create(fs.SearchInFiles));
        tools.Add(AIFunctionFactory.Create(fs.DeleteFile));

        // SQL tools (need instance for configuration)
        var sql = services.GetRequiredService<SqlAnalystTools>();
        tools.Add(AIFunctionFactory.Create(sql.GetSchemaAsync));
        tools.Add(AIFunctionFactory.Create(sql.ExecuteQueryAsync));
        tools.Add(AIFunctionFactory.Create(sql.AnalyzeTableAsync));

        // Utility tools
        tools.Add(AIFunctionFactory.Create(DateTimeTools.GetCurrentTime));
        tools.Add(AIFunctionFactory.Create(DateTimeTools.DateDifference));
        tools.Add(AIFunctionFactory.Create(CalculatorTools.Calculate));
        tools.Add(AIFunctionFactory.Create(CalculatorTools.Statistics));

        if (toolNames is not null && !toolNames.Contains("all"))
        {
            // Filter to only the requested tools
            var requested = toolNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return tools.Where(t => requested.Contains(t.Name ?? string.Empty));
        }

        return tools;
    }
}

/// <summary>
/// Extension methods for registering all toolbox services.
/// </summary>
public static class ToolboxServiceExtensions
{
    public static IServiceCollection AddNexusToolbox(this IServiceCollection services)
    {
        // Register individual tools
        services.AddSingleton<SysAdminTools>();
        services.AddSingleton<GitTools>();
        services.AddScoped<FileSystemTools>();
        services.AddScoped<SqlAnalystTools>();
        services.AddSingleton<DateTimeTools>();
        services.AddSingleton<CalculatorTools>();

        // Register the tool registry
        services.AddSingleton<IToolRegistry, NexusToolRegistry>();

        return services;
    }
}

// Extension helper to convert single AITool to IEnumerable
file static class AIToolExtensions
{
    public static IEnumerable<AITool> AsEnumerable<T>(this T tool) where T : AITool
    {
        yield return tool;
    }
}
