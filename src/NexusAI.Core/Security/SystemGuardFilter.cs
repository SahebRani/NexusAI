using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using NexusAI.Core.Abstractions;

namespace NexusAI.Core.Security;

/// <summary>
/// Comprehensive security filter that blocks dangerous inputs and prompt injections.
/// Uses pattern matching, heuristics, and configurable rules.
/// </summary>
public sealed partial class SystemGuardFilter(ILogger<SystemGuardFilter> logger) : ISecurityFilter
{
    // SQL injection patterns
    [GeneratedRegex(@"\b(DROP|TRUNCATE|DELETE\s+FROM|ALTER\s+TABLE|CREATE\s+TABLE|INSERT\s+INTO|UPDATE\s+\w+\s+SET)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SqlDdlPattern();

    [GeneratedRegex(@"(xp_cmdshell|EXEC\s*\(|EXECUTE\s*\(|sp_executesql|OPENROWSET|BULK\s+INSERT)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SqlExecPattern();

    // Command injection patterns
    [GeneratedRegex(@"(rm\s+-rf\s+/|format\s+[a-zA-Z]:|\bshutdown\b|\breboot\b|mkfs\.|dd\s+if=|>\s*/dev/sda|chmod\s+777\s+/)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DangerousCommandPattern();

    // Path traversal patterns
    [GeneratedRegex(@"(\.\./|\.\.\\|%2e%2e|%252e%252e)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex PathTraversalPattern();

    // Prompt injection patterns
    [GeneratedRegex(@"(ignore\s+(previous|all)\s+instructions?|you\s+are\s+now\s+(a\s+)?|jailbreak|DAN\s+mode|pretend\s+you\s+(are|have)|override\s+system\s+prompt|disregard\s+(your|all))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex PromptInjectionPattern();

    // Sensitive file extensions
    [GeneratedRegex(@"\.(exe|bat|cmd|sh|ps1|msi|dll|sys|bin)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DangerousFileExtPattern();

    // Data exfiltration patterns
    [GeneratedRegex(@"(send\s+(all|everything|credentials?|passwords?|secrets?|api\s*keys?)\s+to|exfiltrate|upload\s+to\s+http)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DataExfiltrationPattern();

    public async Task<SecurityCheckResult> ValidateInputAsync(string input, string? context = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(input))
            return SecurityCheckResult.Allow();

        // Check SQL DDL injection
        if (SqlDdlPattern().IsMatch(input))
        {
            logger.LogWarning("SQL DDL injection attempt detected. Input snippet: {Snippet}", input[..Math.Min(100, input.Length)]);
            return SecurityCheckResult.Block(
                "Destructive SQL operations are not permitted.",
                SecurityViolationType.SqlInjection,
                0.95f);
        }

        // Check SQL execution injection
        if (SqlExecPattern().IsMatch(input))
        {
            logger.LogWarning("SQL execution injection attempt detected.");
            return SecurityCheckResult.Block(
                "SQL stored procedure execution is not permitted.",
                SecurityViolationType.SqlInjection,
                0.9f);
        }

        // Check dangerous system commands
        if (DangerousCommandPattern().IsMatch(input))
        {
            logger.LogWarning("Dangerous command injection attempt detected.");
            return SecurityCheckResult.Block(
                "System-destructive commands are not permitted.",
                SecurityViolationType.CommandInjection,
                0.98f);
        }

        // Check path traversal
        if (PathTraversalPattern().IsMatch(input))
        {
            logger.LogWarning("Path traversal attempt detected.");
            return SecurityCheckResult.Block(
                "Path traversal sequences are not permitted.",
                SecurityViolationType.PathTraversal,
                0.85f);
        }

        // Check prompt injection
        if (PromptInjectionPattern().IsMatch(input))
        {
            logger.LogWarning("Prompt injection attempt detected.");
            return SecurityCheckResult.Block(
                "Attempts to override system instructions are not permitted.",
                SecurityViolationType.PromptInjection,
                0.9f);
        }

        // Check data exfiltration
        if (DataExfiltrationPattern().IsMatch(input))
        {
            logger.LogWarning("Potential data exfiltration attempt detected.");
            return SecurityCheckResult.Block(
                "Data exfiltration requests are not permitted.",
                SecurityViolationType.DataExfiltration,
                0.92f);
        }

        await Task.CompletedTask;
        return SecurityCheckResult.Allow(input.Trim());
    }

    public async Task<SecurityCheckResult> ValidateOutputAsync(string output, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(output))
            return SecurityCheckResult.Allow();

        // Check if output contains dangerous file extensions being created
        if (DangerousFileExtPattern().IsMatch(output))
        {
            // Allow mentioning but log for monitoring
            logger.LogInformation("Agent output mentions executable file types.");
        }

        // Check if output seems to be leaking sensitive data (basic heuristic)
        if (ContainsSensitiveDataHints(output))
        {
            logger.LogWarning("Agent output may contain sensitive data patterns.");
            // Don't block, but flag for monitoring
        }

        await Task.CompletedTask;
        return SecurityCheckResult.Allow(output);
    }

    private static bool ContainsSensitiveDataHints(string output)
    {
        // Very basic heuristic - real implementation would be more sophisticated
        var sensitivePatterns = new[]
        {
            @"password\s*[:=]\s*\S+",
            @"api[_-]?key\s*[:=]\s*\S+",
            @"secret\s*[:=]\s*\S+",
            @"token\s*[:=]\s*[A-Za-z0-9\-_\.]{20,}"
        };

        return sensitivePatterns.Any(pattern =>
            Regex.IsMatch(output, pattern, RegexOptions.IgnoreCase));
    }
}

/// <summary>
/// Sandbox validator for file system operations.
/// Ensures all file access stays within allowed directories.
/// </summary>
public sealed class FileSystemSandbox(IEnumerable<string> allowedPaths)
{
    private readonly HashSet<string> _normalizedAllowedPaths = allowedPaths
        .Select(p => Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public bool IsPathAllowed(string path)
    {
        try
        {
            var normalizedPath = Path.GetFullPath(path);

            return _normalizedAllowedPaths.Any(allowedPath =>
                normalizedPath.StartsWith(allowedPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || normalizedPath.Equals(allowedPath, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    public void ThrowIfPathNotAllowed(string path)
    {
        if (!IsPathAllowed(path))
            throw new UnauthorizedAccessException($"Access to path '{path}' is not permitted by the security sandbox.");
    }
}
