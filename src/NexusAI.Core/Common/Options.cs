namespace NexusAI.Core.Common;

/// <summary>Options for Ollama connection.</summary>
public sealed class OllamaOptions
{
    public const string SectionName = "Ollama";

    public string BaseUrl { get; set; } = "http://localhost:11434";
    public string DefaultChatModel { get; set; } = "llama3.2";
    public string EmbeddingModel { get; set; } = "nomic-embed-text";
    public int TimeoutSeconds { get; set; } = 300;
    public int MaxRetries { get; set; } = 3;
    public bool HealthCheckEnabled { get; set; } = true;
}

/// <summary>Options for PostgreSQL vector store.</summary>
public sealed class PostgresVectorOptions
{
    public const string SectionName = "PostgresVector";

    public string ConnectionString { get; set; } = string.Empty;
    public string DefaultCollection { get; set; } = "nexusai_documents";
    public int EmbeddingDimensions { get; set; } = 768;
    public int ChunkSize { get; set; } = 512;
    public int ChunkOverlap { get; set; } = 64;
    public float MinRelevanceScore { get; set; } = 0.6f;
}

/// <summary>Options for agent security.</summary>
public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public bool EnableInputFilter { get; set; } = true;
    public bool EnableOutputFilter { get; set; } = true;
    public List<string> AllowedSandboxPaths { get; set; } = [];
    public int MaxInputLength { get; set; } = 32_000;
    public int MaxOutputLength { get; set; } = 64_000;
    public bool LogSecurityEvents { get; set; } = true;
}

/// <summary>Options for the autonomous monitor background service.</summary>
public sealed class AutonomousMonitorOptions
{
    public const string SectionName = "AutonomousMonitor";

    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 300; // 5 minutes
    public double CpuAlertThreshold { get; set; } = 85.0;
    public double MemoryAlertThreshold { get; set; } = 85.0;
    public double DiskAlertThreshold { get; set; } = 90.0;
    public List<string> CriticalProcesses { get; set; } = ["ollama"];
    public bool AutoRemediate { get; set; }
}

/// <summary>Options for agent evaluation (AI Judge).</summary>
public sealed class EvaluationOptions
{
    public const string SectionName = "Evaluation";

    public string JudgeModel { get; set; } = "llama3.2";
    public float MinAcceptableScore { get; set; } = 0.7f;
    public bool EvaluateAllResponses { get; set; }
    public bool EnableSafetyEvaluation { get; set; } = true;
}

/// <summary>General agent framework options.</summary>
public sealed class AgentFrameworkOptions
{
    public const string SectionName = "AgentFramework";

    public int DefaultMaxIterations { get; set; } = 10;
    public int DefaultMaxTokens { get; set; } = 4096;
    public float DefaultTemperature { get; set; } = 0.7f;
    public bool EnableTelemetry { get; set; } = true;
    public bool EnableStreaming { get; set; } = true;
    public string AgentConfigPath { get; set; } = "config/agents.yaml";
}
