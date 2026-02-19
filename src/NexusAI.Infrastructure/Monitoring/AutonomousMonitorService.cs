using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NexusAI.Core.Abstractions;
using NexusAI.Core.Common;
using NexusAI.Core.Domain.Entities;
using NexusAI.Core.Events;

namespace NexusAI.Infrastructure.Monitoring;

/// <summary>
/// Autonomous background service that monitors system health and
/// dispatches alerts to agent team when issues are detected.
/// Uses PeriodicTimer for precise interval control.
/// </summary>
public sealed class AutonomousMonitorService(
    IServiceScopeFactory scopeFactory,
    IOptions<AutonomousMonitorOptions> options,
    ILogger<AutonomousMonitorService> logger) : BackgroundService
{
    private readonly AutonomousMonitorOptions _opts = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_opts.Enabled)
        {
            logger.LogInformation("Autonomous monitor is disabled via configuration.");
            return;
        }

        logger.LogInformation("Autonomous Monitor started. Interval: {Interval}s", _opts.IntervalSeconds);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_opts.IntervalSeconds));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunMonitorCycleAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Error during autonomous monitor cycle.");
            }
        }
    }

    private async Task RunMonitorCycleAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var agentService = scope.ServiceProvider.GetRequiredService<IAgentService>();

        var alerts = new List<SystemAlert>();

        // Check memory usage
        var memAlert = CheckMemoryUsage();
        if (memAlert is not null) alerts.Add(memAlert);

        // Check CPU usage
        var cpuAlert = await CheckCpuUsageAsync();
        if (cpuAlert is not null) alerts.Add(cpuAlert);

        // Check disk usage
        var diskAlert = CheckDiskUsage();
        if (diskAlert is not null) alerts.Add(diskAlert);

        // Check critical processes
        var processAlerts = CheckCriticalProcesses();
        alerts.AddRange(processAlerts);

        if (alerts.Count > 0)
        {
            logger.LogWarning("Monitor detected {Count} alert(s)", alerts.Count);

            foreach (var alert in alerts)
            {
                // Publish event for other handlers
                await mediator.Publish(new SystemAlertRaisedEvent(alert), ct);

                // Ask agent to analyze and recommend remediation
                if (_opts.AutoRemediate)
                {
                    await RequestAgentAnalysisAsync(agentService, alert, ct);
                }
            }
        }
        else
        {
            logger.LogDebug("Monitor cycle completed - system healthy.");
        }
    }

    private SystemAlert? CheckMemoryUsage()
    {
        var process = Process.GetCurrentProcess();
        var totalMemory = GC.GetTotalMemory(forceFullCollection: false);
        var workingSet = process.WorkingSet64;

        // Use performance counter or calculate from available memory
        var gcInfo = GC.GetGCMemoryInfo();
        var memoryUsagePercent = gcInfo.TotalAvailableMemoryBytes > 0
            ? (double)(gcInfo.TotalAvailableMemoryBytes - gcInfo.MemoryLoadBytes) / gcInfo.TotalAvailableMemoryBytes * 100
            : 0;

        // Simpler approach: check if we're using more than threshold of committed memory
        var usagePercent = workingSet > 0
            ? Math.Min(100, (double)workingSet / (gcInfo.TotalAvailableMemoryBytes > 0 ? gcInfo.TotalAvailableMemoryBytes : 4_294_967_296L) * 100)
            : 0;

        if (usagePercent > _opts.MemoryAlertThreshold)
        {
            return new SystemAlert
            {
                Severity = usagePercent > 95 ? "critical" : "warning",
                Category = "memory",
                Message = $"Memory usage is at {usagePercent:F1}% (threshold: {_opts.MemoryAlertThreshold}%)",
                Recommendation = "Consider restarting services or increasing available memory.",
                Data = new Dictionary<string, object>
                {
                    { "usage_percent", usagePercent },
                    { "working_set_mb", workingSet / 1_048_576 },
                    { "threshold", _opts.MemoryAlertThreshold }
                }
            };
        }

        return null;
    }

    private static async Task<SystemAlert?> CheckCpuUsageAsync()
    {
        // Sample CPU usage over 100ms window
        var startTime = DateTime.UtcNow;
        var startCpu = Process.GetCurrentProcess().TotalProcessorTime;

        await Task.Delay(100);

        var endTime = DateTime.UtcNow;
        var endCpu = Process.GetCurrentProcess().TotalProcessorTime;

        var cpuUsedMs = (endCpu - startCpu).TotalMilliseconds;
        var totalMs = (endTime - startTime).TotalMilliseconds * Environment.ProcessorCount;
        var cpuPercent = (cpuUsedMs / totalMs) * 100;

        // Only alert on sustained high CPU (simple threshold check)
        if (cpuPercent > 85)
        {
            return new SystemAlert
            {
                Severity = "warning",
                Category = "cpu",
                Message = $"CPU usage spike detected at {cpuPercent:F1}%",
                Recommendation = "Check for runaway processes or consider load balancing.",
                Data = new Dictionary<string, object>
                {
                    { "cpu_percent", cpuPercent },
                    { "processor_count", Environment.ProcessorCount }
                }
            };
        }

        return null;
    }

    private SystemAlert? CheckDiskUsage()
    {
        var drives = DriveInfo.GetDrives()
            .Where(d => d.IsReady && d.DriveType == DriveType.Fixed);

        foreach (var drive in drives)
        {
            try
            {
                var usedPercent = (double)(drive.TotalSize - drive.AvailableFreeSpace) / drive.TotalSize * 100;

                if (usedPercent > _opts.DiskAlertThreshold)
                {
                    return new SystemAlert
                    {
                        Severity = usedPercent > 95 ? "critical" : "warning",
                        Category = "disk",
                        Message = $"Disk '{drive.Name}' is {usedPercent:F1}% full",
                        Recommendation = $"Free up disk space on {drive.Name}. Available: {drive.AvailableFreeSpace / 1_073_741_824L}GB",
                        Data = new Dictionary<string, object>
                        {
                            { "drive", drive.Name },
                            { "usage_percent", usedPercent },
                            { "available_gb", drive.AvailableFreeSpace / 1_073_741_824L },
                            { "total_gb", drive.TotalSize / 1_073_741_824L }
                        }
                    };
                }
            }
            catch { /* Skip drives that can't be read */ }
        }

        return null;
    }

    private IEnumerable<SystemAlert> CheckCriticalProcesses()
    {
        var alerts = new List<SystemAlert>();

        foreach (var processName in _opts.CriticalProcesses)
        {
            var processes = Process.GetProcessesByName(processName);

            if (processes.Length == 0)
            {
                alerts.Add(new SystemAlert
                {
                    Severity = "critical",
                    Category = "process",
                    Message = $"Critical process '{processName}' is not running!",
                    Recommendation = $"Restart '{processName}' immediately.",
                    Data = new Dictionary<string, object>
                    {
                        { "process_name", processName },
                        { "expected_running", true },
                        { "actual_running", false }
                    }
                });
            }
        }

        return alerts;
    }

    private async Task RequestAgentAnalysisAsync(IAgentService agentService, SystemAlert alert, CancellationToken ct)
    {
        try
        {
            var prompt = $"""
                System Alert Detected:
                Severity: {alert.Severity}
                Category: {alert.Category}
                Message: {alert.Message}
                
                Provide a brief technical analysis and specific remediation steps.
                Keep response concise and actionable.
                """;

            var analysis = await agentService.RunAsync("sysadmin", prompt, ct: ct);
            alert.Recommendation = analysis;

            logger.LogInformation("Agent analysis for alert: {Analysis}", analysis[..Math.Min(200, analysis.Length)]);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to get agent analysis for alert.");
        }
    }
}
