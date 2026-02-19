using Microsoft.EntityFrameworkCore;
using NexusAI.Core.Domain.Entities;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace NexusAI.Infrastructure.Database;

/// <summary>
/// Main application DbContext with pgvector support for RAG.
/// </summary>
public sealed class NexusDbContext(DbContextOptions<NexusDbContext> options) : DbContext(options)
{
    public DbSet<ChatSession> ChatSessions => Set<ChatSession>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();
    public DbSet<DocumentChunkEntity> DocumentChunks => Set<DocumentChunkEntity>();
    public DbSet<AgentDefinitionEntity> AgentDefinitions => Set<AgentDefinitionEntity>();
    public DbSet<WorkflowExecution> WorkflowExecutions => Set<WorkflowExecution>();
    public DbSet<EvaluationResult> EvaluationResults => Set<EvaluationResult>();
    public DbSet<SystemAlert> SystemAlerts => Set<SystemAlert>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Enable pgvector extension
        modelBuilder.HasPostgresExtension("vector");

        // ChatSession configuration
        modelBuilder.Entity<ChatSession>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.UserId).HasMaxLength(256).IsRequired();
            entity.Property(e => e.Title).HasMaxLength(512);
            entity.Property(e => e.AgentName).HasMaxLength(128);
            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => e.CreatedAt);
            entity.Property(e => e.Metadata)
                .HasColumnType("jsonb");
            entity.HasMany(e => e.Messages)
                .WithOne()
                .HasForeignKey(m => m.SessionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ChatMessage configuration
        modelBuilder.Entity<ChatMessage>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Role).HasMaxLength(32).IsRequired();
            entity.Property(e => e.Content).IsRequired();
            entity.Property(e => e.AgentName).HasMaxLength(128);
            entity.Property(e => e.Metadata).HasColumnType("jsonb");
            entity.HasIndex(e => e.SessionId);
            entity.HasIndex(e => e.CreatedAt);
        });

        // KnowledgeDocument configuration
        modelBuilder.Entity<KnowledgeDocument>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).HasMaxLength(512);
            entity.Property(e => e.Source).HasMaxLength(1024);
            entity.Property(e => e.ContentType).HasMaxLength(128);
            entity.Property(e => e.CollectionName).HasMaxLength(256);
            entity.Property(e => e.Tags).HasColumnType("jsonb");
            entity.HasIndex(e => e.CollectionName);
        });

        // DocumentChunk with pgvector embedding
        modelBuilder.Entity<DocumentChunkEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.DocumentId);
            entity.HasIndex(e => e.CollectionName);

            // pgvector column for embeddings
            entity.Property(e => e.Embedding)
                .HasColumnType("vector(768)"); // nomic-embed-text dimension

            // Create HNSW index for fast ANN search
            entity.HasIndex(e => e.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops")
                .HasStorageParameters(new Dictionary<string, string>
                {
                    { "m", "16" },
                    { "ef_construction", "64" }
                });
        });

        // AgentDefinition
        modelBuilder.Entity<AgentDefinitionEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(128).IsRequired();
            entity.HasIndex(e => e.Name).IsUnique();
            entity.Property(e => e.Tools).HasColumnType("jsonb");
            entity.Property(e => e.CapabilitiesJson).HasColumnType("jsonb");
        });

        // WorkflowExecution
        modelBuilder.Entity<WorkflowExecution>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.WorkflowName).HasMaxLength(256);
            entity.Property(e => e.Status).HasMaxLength(32);
            entity.Property(e => e.State).HasColumnType("jsonb");
            entity.HasMany(e => e.Steps).WithOne().OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.StartedAt);
        });

        // EvaluationResult
        modelBuilder.Entity<EvaluationResult>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.SessionId);
            entity.HasIndex(e => e.EvaluatedAt);
        });

        // SystemAlert
        modelBuilder.Entity<SystemAlert>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Severity).HasMaxLength(32);
            entity.Property(e => e.Category).HasMaxLength(128);
            entity.Property(e => e.Data).HasColumnType("jsonb");
            entity.HasIndex(e => new { e.IsResolved, e.OccurredAt });
        });

        // WorkflowStep (owned by WorkflowExecution)
        modelBuilder.Entity<WorkflowStep>(entity =>
        {
            entity.HasKey(e => new { e.ExecutionId, e.Index });
            entity.Property(e => e.Name).HasMaxLength(256);
            entity.Property(e => e.Status).HasMaxLength(32);
        });
    }
}

/// <summary>
/// EF Core entity for document chunks with vector embedding.
/// Separates pgvector concerns from the domain model.
/// </summary>
public sealed class DocumentChunkEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DocumentId { get; set; }
    public string CollectionName { get; set; } = "default";
    public string Content { get; set; } = string.Empty;
    public int ChunkIndex { get; set; }
    public int TokenCount { get; set; }
    public Vector? Embedding { get; set; }

    public float CalculateCosineSimilarity(Vector query)
    {
        // pgvector handles this natively via SQL, this is for in-memory fallback
        if (Embedding is null) return 0f;
        return 1f; // placeholder, actual calculation done by EF/pgvector
    }
}

/// <summary>
/// EF Core entity for agent definitions.
/// </summary>
public sealed class AgentDefinitionEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Instructions { get; set; } = string.Empty;
    public string ModelId { get; set; } = "llama3.2";
    public List<string> Tools { get; set; } = [];
    public string CapabilitiesJson { get; set; } = "{}";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;
}

// EF Core needs a foreign key property on WorkflowStep
public partial class WorkflowStep
{
    public Guid ExecutionId { get; set; }
}
