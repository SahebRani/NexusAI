using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using NexusAI.Core.Abstractions;
using NexusAI.Core.Security;

namespace NexusAI.Toolbox.FileSystem;

/// <summary>
/// Sandboxed file system operations.
/// All operations are restricted to configured allowed paths.
/// </summary>
public sealed class FileSystemTools(
    FileSystemSandbox sandbox,
    ILogger<FileSystemTools> logger) : IInvocableTool
{
    public string Name => "filesystem";
    public string Description => "Sandboxed file system operations: read, write, list, search";
    public string Category => "development";

    [AIFunction("read_file", "Read the contents of a text file")]
    public string ReadFile(
        [System.ComponentModel.Description("Absolute or relative path to the file")] string path,
        [System.ComponentModel.Description("Maximum number of lines to read (0 = all)")] int maxLines = 0,
        [System.ComponentModel.Description("Line number to start from (1-based)")] int startLine = 1)
    {
        try
        {
            sandbox.ThrowIfPathNotAllowed(path);

            if (!File.Exists(path))
                return JsonSerializer.Serialize(new { success = false, error = $"File not found: {path}" });

            var lines = File.ReadAllLines(path, Encoding.UTF8);
            var totalLines = lines.Length;

            var selectedLines = lines
                .Skip(startLine - 1)
                .Take(maxLines > 0 ? maxLines : int.MaxValue)
                .ToArray();

            return JsonSerializer.Serialize(new
            {
                success = true,
                path,
                total_lines = totalLines,
                returned_lines = selectedLines.Length,
                truncated = maxLines > 0 && totalLines > maxLines + startLine - 1,
                content = string.Join('\n', selectedLines)
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning("Sandbox violation attempt on file: {Path}", path);
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
    }

    [AIFunction("write_file", "Write content to a file (creates or overwrites)")]
    public string WriteFile(
        [System.ComponentModel.Description("Absolute or relative path to write to")] string path,
        [System.ComponentModel.Description("Content to write")] string content,
        [System.ComponentModel.Description("Append to existing file instead of overwriting")] bool append = false)
    {
        try
        {
            sandbox.ThrowIfPathNotAllowed(path);

            // Ensure parent directory exists
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            if (append)
            {
                File.AppendAllText(path, content, Encoding.UTF8);
            }
            else
            {
                File.WriteAllText(path, content, Encoding.UTF8);
            }

            var fileInfo = new FileInfo(path);

            return JsonSerializer.Serialize(new
            {
                success = true,
                path,
                mode = append ? "append" : "overwrite",
                bytes_written = Encoding.UTF8.GetByteCount(content),
                file_size_bytes = fileInfo.Length,
                modified_at = fileInfo.LastWriteTimeUtc
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning("Sandbox violation attempt on write to: {Path}", path);
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
    }

    [AIFunction("list_files", "List files and directories in a path")]
    public string ListFiles(
        [System.ComponentModel.Description("Directory path to list")] string path,
        [System.ComponentModel.Description("File pattern to filter (e.g., *.cs, *.json)")] string pattern = "*",
        [System.ComponentModel.Description("Include subdirectories recursively")] bool recursive = false)
    {
        try
        {
            sandbox.ThrowIfPathNotAllowed(path);

            if (!Directory.Exists(path))
                return JsonSerializer.Serialize(new { success = false, error = $"Directory not found: {path}" });

            var searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;

            var files = Directory.GetFiles(path, pattern, searchOption)
                .Select(f =>
                {
                    var info = new FileInfo(f);
                    return new
                    {
                        name = info.Name,
                        path = f,
                        size_bytes = info.Length,
                        modified = info.LastWriteTimeUtc,
                        extension = info.Extension
                    };
                })
                .Take(500) // Safety limit
                .ToList();

            var directories = recursive
                ? []
                : Directory.GetDirectories(path)
                    .Select(d => new { name = Path.GetFileName(d), path = d })
                    .ToList();

            return JsonSerializer.Serialize(new
            {
                success = true,
                path,
                pattern,
                recursive,
                total_files = files.Count,
                total_directories = directories.Count,
                files,
                directories
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning("Sandbox violation attempt on list: {Path}", path);
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
    }

    [AIFunction("search_files", "Search for text content within files in a directory")]
    public string SearchInFiles(
        [System.ComponentModel.Description("Directory to search in")] string directoryPath,
        [System.ComponentModel.Description("Text to search for")] string searchText,
        [System.ComponentModel.Description("File pattern to search in (e.g., *.cs)")] string filePattern = "*.*",
        [System.ComponentModel.Description("Case-sensitive search")] bool caseSensitive = false,
        [System.ComponentModel.Description("Maximum results to return")] int maxResults = 50)
    {
        try
        {
            sandbox.ThrowIfPathNotAllowed(directoryPath);

            var comparison = caseSensitive
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase;

            var matches = new List<object>();
            var filesSearched = 0;

            foreach (var file in Directory.EnumerateFiles(directoryPath, filePattern, SearchOption.AllDirectories))
            {
                if (matches.Count >= maxResults) break;

                try
                {
                    filesSearched++;
                    var lines = File.ReadAllLines(file, Encoding.UTF8);

                    for (var lineNum = 0; lineNum < lines.Length; lineNum++)
                    {
                        if (lines[lineNum].Contains(searchText, comparison))
                        {
                            matches.Add(new
                            {
                                file = Path.GetRelativePath(directoryPath, file),
                                line_number = lineNum + 1,
                                line = lines[lineNum].Trim(),
                                context_before = lineNum > 0 ? lines[lineNum - 1].Trim() : null,
                                context_after = lineNum < lines.Length - 1 ? lines[lineNum + 1].Trim() : null
                            });

                            if (matches.Count >= maxResults) break;
                        }
                    }
                }
                catch { /* Skip files that can't be read */ }
            }

            return JsonSerializer.Serialize(new
            {
                success = true,
                search_text = searchText,
                files_searched = filesSearched,
                total_matches = matches.Count,
                truncated = matches.Count >= maxResults,
                matches
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (UnauthorizedAccessException ex)
        {
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
    }

    [AIFunction("delete_file", "Delete a file (with sandbox protection)")]
    public string DeleteFile(
        [System.ComponentModel.Description("Path to the file to delete")] string path)
    {
        try
        {
            sandbox.ThrowIfPathNotAllowed(path);

            if (!File.Exists(path))
                return JsonSerializer.Serialize(new { success = false, error = $"File not found: {path}" });

            var fileName = Path.GetFileName(path);
            File.Delete(path);

            logger.LogWarning("File deleted via agent tool: {Path}", path);

            return JsonSerializer.Serialize(new
            {
                success = true,
                message = $"File '{fileName}' deleted successfully.",
                path
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
    }

    public Task<ToolResult> InvokeAsync(ToolInvocation invocation, CancellationToken ct = default)
    {
        var result = invocation.ToolName switch
        {
            "read_file" => ReadFile(
                invocation.Parameters.GetValueOrDefault("path")?.ToString() ?? string.Empty,
                int.TryParse(invocation.Parameters.GetValueOrDefault("maxLines")?.ToString(), out var ml) ? ml : 0),
            "write_file" => WriteFile(
                invocation.Parameters.GetValueOrDefault("path")?.ToString() ?? string.Empty,
                invocation.Parameters.GetValueOrDefault("content")?.ToString() ?? string.Empty),
            "list_files" => ListFiles(
                invocation.Parameters.GetValueOrDefault("path")?.ToString() ?? string.Empty,
                invocation.Parameters.GetValueOrDefault("pattern")?.ToString() ?? "*"),
            "search_files" => SearchInFiles(
                invocation.Parameters.GetValueOrDefault("directoryPath")?.ToString() ?? string.Empty,
                invocation.Parameters.GetValueOrDefault("searchText")?.ToString() ?? string.Empty),
            "delete_file" => DeleteFile(
                invocation.Parameters.GetValueOrDefault("path")?.ToString() ?? string.Empty),
            _ => JsonSerializer.Serialize(new { error = $"Unknown tool: {invocation.ToolName}" })
        };

        return Task.FromResult(ToolResult.Ok(result));
    }
}
