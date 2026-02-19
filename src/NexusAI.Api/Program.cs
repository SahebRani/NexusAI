using Microsoft.EntityFrameworkCore;
using NexusAI.Agents.Evaluation;
using NexusAI.Agents.MultiAgent;
using NexusAI.Api.Hubs;
using NexusAI.Api.Middleware;
using NexusAI.Core.Abstractions;
using NexusAI.Infrastructure;
using NexusAI.Infrastructure.Database;
using NexusAI.Toolbox;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// ─── Core Services ────────────────────────────────────────────────────────

builder.Services.AddControllers();
builder.Services.AddSignalR(opts =>
{
    opts.EnableDetailedErrors = builder.Environment.IsDevelopment();
    opts.MaximumReceiveMessageSize = 1_048_576; // 1MB
});

// OpenAPI with Scalar UI
builder.Services.AddOpenApi(opts =>
{
    opts.AddDocumentTransformer((doc, _, _) =>
    {
        doc.Info.Title = "NexusAI - Agentic Intelligence Platform API";
        doc.Info.Version = "v1.0.0-preview";
        doc.Info.Description = """
            NexusAI is a comprehensive AI agent platform built on Microsoft Agent Framework.
            Features include multi-agent orchestration, RAG with PostgreSQL/pgvector,
            streaming responses, MCP tools, autonomous monitoring, and evaluation.
            """;
        return Task.CompletedTask;
    });
});

// ─── Infrastructure ───────────────────────────────────────────────────────

builder.Services.AddNexusAIInfrastructure(builder.Configuration);
builder.Services.AddNexusToolbox();

// Multi-agent team
builder.Services.AddScoped<NexusAgentTeam>();
builder.Services.AddScoped<IAgentEvaluator, AIJudgeEvaluator>();

// HTTP context accessor for trace IDs
builder.Services.AddHttpContextAccessor();

// ─── CORS ─────────────────────────────────────────────────────────────────

builder.Services.AddCors(opts =>
{
    opts.AddDefaultPolicy(policy =>
    {
        policy
            .WithOrigins(
                "http://localhost:5001",   // Blazor dev
                "https://localhost:5001",
                "http://localhost:3000",   // Any frontend dev
                "https://localhost:3000")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials(); // Required for SignalR
    });
});

// ─── OpenTelemetry ────────────────────────────────────────────────────────

var otlpEndpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"] ?? "http://localhost:4317";
var serviceName = "nexusai-api";
var serviceVersion = "1.0.0-preview";

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource =>
        resource.AddService(serviceName, serviceVersion: serviceVersion))
    .WithTracing(tracing =>
    {
        tracing
            .AddAspNetCoreInstrumentation(opts =>
            {
                opts.RecordException = true;
            })
            .AddHttpClientInstrumentation()
            .AddOtlpExporter(opts => opts.Endpoint = new Uri(otlpEndpoint));

        if (builder.Environment.IsDevelopment())
            tracing.AddConsoleExporter();
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation()
            .AddOtlpExporter(opts => opts.Endpoint = new Uri(otlpEndpoint));
    });

// Logging with OpenTelemetry
builder.Logging.AddOpenTelemetry(logging =>
{
    logging
        .SetResourceBuilder(ResourceBuilder.CreateDefault()
            .AddService(serviceName, serviceVersion: serviceVersion))
        .AddOtlpExporter(opts => opts.Endpoint = new Uri(otlpEndpoint));
});

// ─── Build App ────────────────────────────────────────────────────────────

var app = builder.Build();

// ─── Database Migration ───────────────────────────────────────────────────

using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<NexusDbContext>();
        await db.Database.MigrateAsync();
        app.Logger.LogInformation("Database migration completed successfully.");
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Database migration failed. Ensure PostgreSQL is running.");
    }

    // Seed default agents
    app.Services.SeedDefaultAgents();
    app.Logger.LogInformation("Default agents registered.");
}

// ─── Middleware Pipeline ───────────────────────────────────────────────────

app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseMiddleware<RequestLoggingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(opts =>
    {
        opts.Title = "NexusAI API";
        opts.Theme = Scalar.AspNetCore.ScalarTheme.DeepSpace;
        opts.WithDefaultHttpClient(Scalar.AspNetCore.ScalarTarget.CSharp, Scalar.AspNetCore.ScalarClient.HttpClient);
    });
}

app.UseCors();
app.UseRouting();
app.UseAuthorization();

// ─── Endpoints ────────────────────────────────────────────────────────────

app.MapControllers();
app.MapHub<NexusHub>("/hubs/nexus");

// Health checks
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var response = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                description = e.Value.Description,
                duration_ms = e.Value.Duration.TotalMilliseconds
            }),
            total_duration_ms = report.TotalDuration.TotalMilliseconds,
            timestamp = DateTime.UtcNow
        };

        await context.Response.WriteAsJsonAsync(response);
    }
});

app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

// Root info endpoint
app.MapGet("/", () => new
{
    name = "NexusAI - Agentic Intelligence Platform",
    version = "1.0.0-preview",
    framework = "Microsoft Agent Framework",
    docs = "/scalar/v1",
    health = "/health",
    signalr_hub = "/hubs/nexus",
    timestamp = DateTime.UtcNow
});

app.Logger.LogInformation("""
    ╔══════════════════════════════════════════════════╗
    ║        NexusAI - Agentic Intelligence Platform       ║
    ║    Microsoft Agent Framework + .NET 11 Preview       ║
    ╚══════════════════════════════════════════════════╝
    """);

await app.RunAsync();
