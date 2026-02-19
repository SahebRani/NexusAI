using System.Text;
using System.Text.Json;
using LibGit2Sharp;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using NexusAI.Core.Abstractions;

namespace NexusAI.Toolbox.Git;

/// <summary>
/// Git operations tools for developer agents.
/// Uses LibGit2Sharp for native Git operations.
/// </summary>
public sealed class GitTools(ILogger<GitTools> logger) : IInvocableTool
{
    public string Name => "git";
    public string Description => "Git repository operations: status, log, diff, commit";
    public string Category => "development";

    [AIFunction("git_status", "Get the current Git repository status including staged, modified, and untracked files")]
    public static string GetGitStatus(
        [System.ComponentModel.Description("Path to the Git repository (defaults to current directory)")] string? repoPath = null)
    {
        var path = repoPath ?? Directory.GetCurrentDirectory();

        try
        {
            using var repo = new Repository(Repository.Discover(path));

            var status = repo.RetrieveStatus(new StatusOptions
            {
                IncludeUntracked = true,
                RecurseUntrackedDirs = true
            });

            return JsonSerializer.Serialize(new
            {
                branch = repo.Head.FriendlyName,
                upstream = repo.Head.TrackedBranch?.FriendlyName,
                is_detached = repo.Info.IsHeadDetached,
                staged = status.Staged.Select(e => new { path = e.FilePath, status = e.State.ToString() }).ToList(),
                modified = status.Modified.Select(e => new { path = e.FilePath, status = e.State.ToString() }).ToList(),
                untracked = status.Untracked.Select(e => e.FilePath).ToList(),
                missing = status.Missing.Select(e => e.FilePath).ToList(),
                total_changes = status.IsDirty ? status.Count() : 0,
                is_clean = !status.IsDirty
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (RepositoryNotFoundException)
        {
            return JsonSerializer.Serialize(new { error = $"No Git repository found at '{path}' or parent directories." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    [AIFunction("git_log", "Get the Git commit history")]
    public static string GetGitLog(
        [System.ComponentModel.Description("Path to the Git repository")] string? repoPath = null,
        [System.ComponentModel.Description("Maximum number of commits to return")] int maxCommits = 20,
        [System.ComponentModel.Description("Filter commits by author name (optional)")] string? authorFilter = null)
    {
        var path = repoPath ?? Directory.GetCurrentDirectory();

        try
        {
            using var repo = new Repository(Repository.Discover(path));

            var commits = repo.Commits
                .QueryBy(new CommitFilter { SortBy = CommitSortStrategies.Topological })
                .Where(c => authorFilter is null || c.Author.Name.Contains(authorFilter, StringComparison.OrdinalIgnoreCase))
                .Take(maxCommits)
                .Select(c => new
                {
                    sha = c.Sha[..8],
                    message = c.MessageShort,
                    author = c.Author.Name,
                    email = c.Author.Email,
                    date = c.Author.When.ToString("yyyy-MM-dd HH:mm:ss"),
                    parents = c.Parents.Select(p => p.Sha[..8]).ToList()
                })
                .ToList();

            return JsonSerializer.Serialize(new
            {
                branch = repo.Head.FriendlyName,
                total_returned = commits.Count,
                commits
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    [AIFunction("git_diff", "Show changes in the working directory or staged changes")]
    public static string GetGitDiff(
        [System.ComponentModel.Description("Path to the Git repository")] string? repoPath = null,
        [System.ComponentModel.Description("Show staged changes instead of working directory")] bool staged = false,
        [System.ComponentModel.Description("Specific file path to diff (optional)")] string? filePath = null)
    {
        var path = repoPath ?? Directory.GetCurrentDirectory();

        try
        {
            using var repo = new Repository(Repository.Discover(path));

            var compareOptions = new CompareOptions { ContextLines = 3 };
            Patch diff;

            if (staged)
            {
                // Show staged changes (index vs HEAD)
                var head = repo.Head.Tip?.Tree;
                diff = repo.Diff.Compare<Patch>(head, DiffTargets.Index, compareOptions);
            }
            else
            {
                // Show working directory changes
                diff = repo.Diff.Compare<Patch>(null, false, compareOptions: compareOptions);
            }

            // Limit diff output to prevent overwhelming the agent
            const int maxDiffChars = 8000;
            var diffText = diff.Content;

            if (diffText.Length > maxDiffChars)
            {
                diffText = diffText[..maxDiffChars] + $"\n\n... [Diff truncated at {maxDiffChars} chars. {diff.Count} files changed total.]";
            }

            return JsonSerializer.Serialize(new
            {
                staged,
                files_changed = diff.Count,
                additions = diff.Sum(p => p.LinesAdded),
                deletions = diff.Sum(p => p.LinesDeleted),
                diff = diffText
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    [AIFunction("git_commit", "Create a Git commit with staged changes")]
    public static string CreateCommit(
        [System.ComponentModel.Description("Commit message (use conventional commits format)")] string message,
        [System.ComponentModel.Description("Author name")] string authorName = "NexusAI Agent",
        [System.ComponentModel.Description("Author email")] string authorEmail = "agent@nexusai.local",
        [System.ComponentModel.Description("Path to the Git repository")] string? repoPath = null)
    {
        if (string.IsNullOrWhiteSpace(message))
            return JsonSerializer.Serialize(new { success = false, error = "Commit message cannot be empty." });

        // Enforce conventional commits format (loose check)
        var validPrefixes = new[] { "feat:", "fix:", "docs:", "style:", "refactor:", "test:", "chore:", "perf:", "ci:", "build:", "revert:" };
        if (!validPrefixes.Any(p => message.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            return JsonSerializer.Serialize(new
            {
                success = false,
                error = "Commit message must follow Conventional Commits format. " +
                        "Valid prefixes: feat:, fix:, docs:, style:, refactor:, test:, chore:, perf:"
            });
        }

        var path = repoPath ?? Directory.GetCurrentDirectory();

        try
        {
            using var repo = new Repository(Repository.Discover(path));

            if (!repo.Index.Any())
            {
                return JsonSerializer.Serialize(new
                {
                    success = false,
                    error = "No staged changes to commit. Use git add first."
                });
            }

            var author = new Signature(authorName, authorEmail, DateTimeOffset.Now);
            var commit = repo.Commit(message, author, author);

            return JsonSerializer.Serialize(new
            {
                success = true,
                sha = commit.Sha[..8],
                message = commit.MessageShort,
                author = commit.Author.Name,
                date = commit.Author.When.ToString("yyyy-MM-dd HH:mm:ss"),
                files_committed = commit.Parents.FirstOrDefault() is { } parent
                    ? repo.Diff.Compare<PatchStats>(parent.Tree, commit.Tree).Count()
                    : 0
            });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
    }

    [AIFunction("git_branches", "List all branches in the repository")]
    public static string ListBranches(
        [System.ComponentModel.Description("Path to the Git repository")] string? repoPath = null,
        [System.ComponentModel.Description("Include remote branches")] bool includeRemote = true)
    {
        var path = repoPath ?? Directory.GetCurrentDirectory();

        try
        {
            using var repo = new Repository(Repository.Discover(path));

            var branches = repo.Branches
                .Where(b => includeRemote || !b.IsRemote)
                .Select(b => new
                {
                    name = b.FriendlyName,
                    is_current = b.IsCurrentRepositoryHead,
                    is_remote = b.IsRemote,
                    tip_sha = b.Tip?.Sha[..8],
                    tip_message = b.Tip?.MessageShort
                })
                .ToList();

            return JsonSerializer.Serialize(new
            {
                current_branch = repo.Head.FriendlyName,
                total_branches = branches.Count,
                branches
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    public Task<ToolResult> InvokeAsync(ToolInvocation invocation, CancellationToken ct = default)
    {
        logger.LogDebug("Git tool invoked: {Tool}", invocation.ToolName);

        var result = invocation.ToolName switch
        {
            "git_status" => GetGitStatus(invocation.Parameters.GetValueOrDefault("repoPath")?.ToString()),
            "git_log" => GetGitLog(
                invocation.Parameters.GetValueOrDefault("repoPath")?.ToString(),
                int.TryParse(invocation.Parameters.GetValueOrDefault("maxCommits")?.ToString(), out var mc) ? mc : 20),
            "git_diff" => GetGitDiff(
                invocation.Parameters.GetValueOrDefault("repoPath")?.ToString(),
                bool.TryParse(invocation.Parameters.GetValueOrDefault("staged")?.ToString(), out var s) && s),
            "git_commit" => CreateCommit(
                invocation.Parameters.GetValueOrDefault("message")?.ToString() ?? string.Empty,
                repoPath: invocation.Parameters.GetValueOrDefault("repoPath")?.ToString()),
            "git_branches" => ListBranches(invocation.Parameters.GetValueOrDefault("repoPath")?.ToString()),
            _ => JsonSerializer.Serialize(new { error = $"Unknown Git tool: {invocation.ToolName}" })
        };

        return Task.FromResult(ToolResult.Ok(result));
    }
}
