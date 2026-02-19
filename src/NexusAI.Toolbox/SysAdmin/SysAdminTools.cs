using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using NexusAI.Core.Abstractions;

namespace NexusAI.Toolbox.SysAdmin;

/// <summary>
/// System administration tools for process management and monitoring.
/// </summary>
public sealed class SysAdminTools(ILogger<SysAdminTools> logger) : IInvocableTool
{
    public string Name => "sysadmin";
    public string Description => "System administration: list processes, kill processes, get system info";
    public string Category => "system";

    // ─── AIFunction definitions for MAF tool calling ──────────────────────

    [AIFunction("list_processes", "List running processes with memory and CPU information")]
    public static string ListProcesses(
        [System.ComponentModel.Description("Filter processes by name (optional)")] string? nameFilter = null,
        [System.ComponentModel.Description("Maximum number of processes to return")] int maxResults = 20)
    {
        try
        {
            var processes = Process.GetProcesses()
                .Where(p => nameFilter is null || p.ProcessName.Contains(nameFilter, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p =>
                {
                    try { return p.WorkingSet64; }
                    catch { return 0L; }
                })
                .Take(maxResults)
                .ToList();

            var result = processes.Select(p =>
            {
                try
                {
                    return new
                    {
                        pid = p.Id,
                        name = p.ProcessName,
                        memory_mb = Math.Round(p.WorkingSet64 / 1_048_576.0, 1),
                        threads = p.Threads.Count,
                        start_time = TryGetStartTime(p),
                        status = p.Responding ? "running" : "not_responding"
                    };
                }
                catch
                {
                    return new
                    {
                        pid = p.Id,
                        name = p.ProcessName,
                        memory_mb = 0.0,
                        threads = 0,
                        start_time = (string?)"unknown",
                        status = "access_denied"
                    };
                }
            }).ToList();

            return JsonSerializer.Serialize(new
            {
                total = result.Count,
                processes = result
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Message });
        }
    }

    [AIFunction("kill_process", "Terminate a process by its PID")]
    public static string KillProcess(
        [System.ComponentModel.Description("Process ID (PID) to terminate")] int pid,
        [System.ComponentModel.Description("Force kill without waiting for graceful shutdown")] bool force = false)
    {
        // Safety: block killing critical system processes
        var criticalPids = new HashSet<int>
        {
            1, // init/systemd on Linux
            0, // System Idle
            4, // System on Windows
        };

        if (criticalPids.Contains(pid))
        {
            return JsonSerializer.Serialize(new
            {
                success = false,
                error = $"Cannot kill protected system process with PID {pid}."
            });
        }

        try
        {
            var process = Process.GetProcessById(pid);
            var processName = process.ProcessName;

            if (force)
            {
                process.Kill(entireProcessTree: true);
            }
            else
            {
                process.CloseMainWindow();
                if (!process.WaitForExit(5000))
                {
                    process.Kill();
                }
            }

            return JsonSerializer.Serialize(new
            {
                success = true,
                message = $"Process '{processName}' (PID: {pid}) has been terminated.",
                method = force ? "force_kill" : "graceful"
            });
        }
        catch (ArgumentException)
        {
            return JsonSerializer.Serialize(new { success = false, error = $"No process with PID {pid} found." });
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { success = false, error = ex.Message });
        }
    }

    [AIFunction("get_system_info", "Get detailed system information including OS, memory, disk, and CPU")]
    public static string GetSystemInfo()
    {
        var drives = DriveInfo.GetDrives()
            .Where(d => d.IsReady)
            .Select(d =>
            {
                try
                {
                    return new
                    {
                        name = d.Name,
                        type = d.DriveType.ToString(),
                        total_gb = Math.Round(d.TotalSize / 1_073_741_824.0, 1),
                        free_gb = Math.Round(d.AvailableFreeSpace / 1_073_741_824.0, 1),
                        used_percent = Math.Round((d.TotalSize - d.AvailableFreeSpace) * 100.0 / d.TotalSize, 1)
                    };
                }
                catch { return null; }
            })
            .Where(d => d is not null)
            .ToList();

        var gcInfo = GC.GetGCMemoryInfo();

        return JsonSerializer.Serialize(new
        {
            os = new
            {
                platform = Environment.OSVersion.Platform.ToString(),
                version = Environment.OSVersion.VersionString,
                machine = Environment.MachineName,
                user = Environment.UserName,
                processor_count = Environment.ProcessorCount,
                is_64bit = Environment.Is64BitOperatingSystem
            },
            memory = new
            {
                total_mb = Math.Round(gcInfo.TotalAvailableMemoryBytes / 1_048_576.0, 1),
                heap_mb = Math.Round(GC.GetTotalMemory(false) / 1_048_576.0, 1),
                gc_gen0_collections = GC.CollectionCount(0),
                gc_gen1_collections = GC.CollectionCount(1),
                gc_gen2_collections = GC.CollectionCount(2)
            },
            runtime = new
            {
                dotnet_version = Environment.Version.ToString(),
                uptime_hours = Math.Round((DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalHours, 2),
                current_pid = Environment.ProcessId
            },
            drives
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    [AIFunction("get_top_processes", "Get top N processes sorted by memory or CPU usage")]
    public static string GetTopProcesses(
        [System.ComponentModel.Description("Sort by: 'memory' or 'cpu'")] string sortBy = "memory",
        [System.ComponentModel.Description("Number of top processes to return")] int top = 10)
    {
        var processes = Process.GetProcesses()
            .Select(p =>
            {
                try
                {
                    return new
                    {
                        pid = p.Id,
                        name = p.ProcessName,
                        memory_mb = Math.Round(p.WorkingSet64 / 1_048_576.0, 1),
                        handles = p.HandleCount,
                        threads = p.Threads.Count
                    };
                }
                catch { return null; }
            })
            .Where(p => p is not null)
            .ToList();

        var sorted = sortBy.ToLower() == "memory"
            ? processes.OrderByDescending(p => p!.memory_mb).Take(top).ToList()
            : processes.OrderByDescending(p => p!.threads).Take(top).ToList();

        return JsonSerializer.Serialize(new
        {
            sort_by = sortBy,
            top,
            processes = sorted
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    public Task<ToolResult> InvokeAsync(ToolInvocation invocation, CancellationToken ct = default)
    {
        logger.LogDebug("SysAdmin tool invoked: {Tool}", invocation.ToolName);

        // This is used for direct invocation outside MAF tool calling
        var result = invocation.ToolName switch
        {
            "list_processes" => ListProcesses(
                invocation.Parameters.GetValueOrDefault("nameFilter")?.ToString(),
                int.TryParse(invocation.Parameters.GetValueOrDefault("maxResults")?.ToString(), out var mr) ? mr : 20),
            "get_system_info" => GetSystemInfo(),
            "get_top_processes" => GetTopProcesses(
                invocation.Parameters.GetValueOrDefault("sortBy")?.ToString() ?? "memory",
                int.TryParse(invocation.Parameters.GetValueOrDefault("top")?.ToString(), out var t) ? t : 10),
            _ => JsonSerializer.Serialize(new { error = $"Unknown tool: {invocation.ToolName}" })
        };

        return Task.FromResult(ToolResult.Ok(result));
    }

    private static string? TryGetStartTime(Process p)
    {
        try { return p.StartTime.ToString("yyyy-MM-dd HH:mm:ss"); }
        catch { return null; }
    }
}
