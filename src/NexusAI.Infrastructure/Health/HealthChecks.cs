using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NexusAI.Core.Common;
using NexusAI.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace NexusAI.Infrastructure.Health;

/// <summary>
/// Health check that verifies Ollama is running and responsive.
/// </summary>
public sealed class OllamaHealthCheck(
    IHttpClientFactory httpClientFactory,
    IOptions<OllamaOptions> options,
    ILogger<OllamaHealthCheck> logger) : IHealthCheck
{
    private readonly OllamaOptions _opts = options.Value;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken ct = default)
    {
        try
        {
            using var client = httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(10);

            var response = await client.GetAsync($"{_opts.BaseUrl}/api/tags", ct);

            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync(ct);
                return HealthCheckResult.Healthy("Ollama is running and responsive.",
                    new Dictionary<string, object>
                    {
                        { "base_url", _opts.BaseUrl },
                        { "model", _opts.DefaultChatModel }
                    });
            }

            return HealthCheckResult.Degraded($"Ollama responded with status {response.StatusCode}");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ollama health check failed.");
            return HealthCheckResult.Unhealthy($"Ollama is unreachable: {ex.Message}",
                exception: ex,
                data: new Dictionary<string, object> { { "base_url", _opts.BaseUrl } });
        }
    }
}

/// <summary>
/// Health check that verifies PostgreSQL database connectivity.
/// </summary>
public sealed class PostgresHealthCheck(
    NexusDbContext dbContext,
    ILogger<PostgresHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken ct = default)
    {
        try
        {
            // Quick connectivity check using a simple query
            await dbContext.Database.ExecuteSqlRawAsync("SELECT 1", ct);

            var canConnect = await dbContext.Database.CanConnectAsync(ct);

            return canConnect
                ? HealthCheckResult.Healthy("PostgreSQL is healthy and responsive.")
                : HealthCheckResult.Unhealthy("Cannot connect to PostgreSQL.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "PostgreSQL health check failed.");
            return HealthCheckResult.Unhealthy($"PostgreSQL error: {ex.Message}", exception: ex);
        }
    }
}
