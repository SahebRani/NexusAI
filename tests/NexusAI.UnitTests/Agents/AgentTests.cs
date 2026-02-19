using NexusAI.Core.Abstractions;
using NexusAI.Core.Domain.Entities;
using NexusAI.Infrastructure.Agents;

namespace NexusAI.UnitTests.Agents;

/// <summary>
/// Tests for the InMemoryAgentRegistry.
/// </summary>
public sealed class AgentRegistryTests
{
    private readonly InMemoryAgentRegistry _sut = new();

    [Fact]
    public void Register_NewAgent_ShouldBeRetrievable()
    {
        var definition = CreateTestAgent("test-agent");

        _sut.Register(definition);

        _sut.Get("test-agent").Should().NotBeNull();
        _sut.Get("test-agent")!.Name.Should().Be("test-agent");
    }

    [Fact]
    public void Get_CaseInsensitive_ShouldWork()
    {
        _sut.Register(CreateTestAgent("MyAgent"));

        _sut.Get("myagent").Should().NotBeNull();
        _sut.Get("MYAGENT").Should().NotBeNull();
        _sut.Get("MyAgent").Should().NotBeNull();
    }

    [Fact]
    public void Get_NonExistentAgent_ShouldReturnNull()
    {
        _sut.Get("does-not-exist").Should().BeNull();
    }

    [Fact]
    public void Register_UpdateExisting_ShouldOverwrite()
    {
        _sut.Register(CreateTestAgent("agent", "v1 description"));
        _sut.Register(CreateTestAgent("agent", "v2 description"));

        _sut.Get("agent")!.Description.Should().Be("v2 description");
    }

    [Fact]
    public void GetAll_ShouldReturnAllRegistered()
    {
        _sut.Register(CreateTestAgent("agent-1"));
        _sut.Register(CreateTestAgent("agent-2"));
        _sut.Register(CreateTestAgent("agent-3"));

        _sut.GetAll().Should().HaveCount(3);
    }

    [Fact]
    public void Exists_RegisteredAgent_ShouldReturnTrue()
    {
        _sut.Register(CreateTestAgent("present"));

        _sut.Exists("present").Should().BeTrue();
        _sut.Exists("absent").Should().BeFalse();
    }

    [Fact]
    public void Register_ThreadSafe_ConcurrentAccess_ShouldNotThrow()
    {
        // Arrange
        var tasks = Enumerable.Range(0, 100)
            .Select(i => Task.Run(() => _sut.Register(CreateTestAgent($"agent-{i}"))));

        // Act & Assert
        var act = async () => await Task.WhenAll(tasks);
        act.Should().NotThrowAsync();
    }

    private static AgentDefinition CreateTestAgent(string name, string description = "Test agent") =>
        new()
        {
            Name = name,
            DisplayName = name,
            Description = description,
            Instructions = "Test instructions",
            ModelId = "llama3.2"
        };
}

/// <summary>
/// Tests for domain entity business logic.
/// </summary>
public sealed class SystemHealthReportTests
{
    [Theory]
    [InlineData(95, 50, true, "critical")]   // CPU > 90%
    [InlineData(50, 95, false, "critical")]  // Memory > 90%
    [InlineData(80, 60, false, "degraded")]  // CPU > 75%
    [InlineData(50, 85, false, "degraded")]  // Memory > 80%
    [InlineData(50, 50, true, "healthy")]    // All good
    [InlineData(50, 50, false, "critical")]  // Ollama down
    public void OverallStatus_ShouldReflectWorstCondition(
        double cpu, double memory, bool ollamaHealthy, string expectedStatus)
    {
        var report = new SystemHealthReport
        {
            CpuUsagePercent = cpu,
            MemoryUsagePercent = memory,
            OllamaHealthy = ollamaHealthy,
            DatabaseHealthy = true,
            VectorDbHealthy = true,
            CacheHealthy = true
        };

        report.OverallStatus.Should().Be(expectedStatus);
    }
}

/// <summary>
/// Tests for document chunk entity.
/// </summary>
public sealed class SecurityCheckResultTests
{
    [Fact]
    public void Allow_ShouldCreateAllowedResult()
    {
        var result = SecurityCheckResult.Allow("sanitized content");

        result.IsAllowed.Should().BeTrue();
        result.SanitizedContent.Should().Be("sanitized content");
        result.BlockReason.Should().BeNull();
        result.ViolationType.Should().Be(SecurityViolationType.None);
    }

    [Fact]
    public void Block_ShouldCreateBlockedResult()
    {
        var result = SecurityCheckResult.Block("SQL injection detected", SecurityViolationType.SqlInjection, 0.95f);

        result.IsAllowed.Should().BeFalse();
        result.BlockReason.Should().Be("SQL injection detected");
        result.ViolationType.Should().Be(SecurityViolationType.SqlInjection);
        result.RiskScore.Should().BeApproximately(0.95f, 0.001f);
    }
}
