using Microsoft.AspNetCore.Mvc;
using NexusAI.Agents.Evaluation;
using NexusAI.Agents.MultiAgent;
using NexusAI.Api.Models;
using NexusAI.Core.Abstractions;

namespace NexusAI.Api.Controllers;

/// <summary>
/// Handles knowledge base operations: document ingestion and semantic search.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public sealed class KnowledgeController(
    IKnowledgeService knowledgeService,
    ILogger<KnowledgeController> logger) : ControllerBase
{
    /// <summary>Ingest a text document into the knowledge base.</summary>
    [HttpPost("ingest/text")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status201Created)]
    public async Task<IActionResult> IngestTextAsync(
        [FromBody] IngestTextRequest request,
        CancellationToken ct = default)
    {
        logger.LogInformation("Ingesting text document '{Title}' into collection '{Collection}'",
            request.Title, request.Collection);

        await knowledgeService.IngestTextAsync(
            request.Content,
            request.Title,
            request.Source ?? "api",
            request.Collection,
            ct);

        var count = await knowledgeService.GetDocumentCountAsync(request.Collection, ct);

        return StatusCode(201, ApiResponse<object>.Ok(new
        {
            message = "Document ingested successfully.",
            title = request.Title,
            collection = request.Collection,
            total_documents_in_collection = count
        }));
    }

    /// <summary>Ingest a file (PDF, TXT, MD) into the knowledge base.</summary>
    [HttpPost("ingest/file")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status201Created)]
    [RequestSizeLimit(50_000_000)] // 50MB limit
    public async Task<IActionResult> IngestFileAsync(
        IFormFile file,
        [FromQuery] string collection = "default",
        CancellationToken ct = default)
    {
        if (file.Length == 0)
            return BadRequest(ApiResponse<object>.Fail("Uploaded file is empty."));

        var allowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".txt", ".md", ".cs", ".json", ".yaml", ".yml"
        };

        var extension = Path.GetExtension(file.FileName);
        if (!allowedExtensions.Contains(extension))
        {
            return BadRequest(ApiResponse<object>.Fail(
                $"File type '{extension}' not supported. Allowed: {string.Join(", ", allowedExtensions)}"));
        }

        logger.LogInformation("Ingesting file '{FileName}' ({Size} bytes)", file.FileName, file.Length);

        await using var stream = file.OpenReadStream();
        await knowledgeService.IngestFileAsync(stream, file.FileName, collection, ct);

        return StatusCode(201, ApiResponse<object>.Ok(new
        {
            message = "File ingested successfully.",
            file_name = file.FileName,
            size_bytes = file.Length,
            collection
        }));
    }

    /// <summary>Search the knowledge base semantically.</summary>
    [HttpGet("search")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchAsync(
        [FromQuery] string query,
        [FromQuery] int topK = 5,
        [FromQuery] string collection = "default",
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return BadRequest(ApiResponse<object>.Fail("Query cannot be empty."));

        var results = await knowledgeService.SearchAsync(query, topK, collection, ct);

        return Ok(ApiResponse<object>.Ok(new
        {
            query,
            collection,
            results = results.Select(r => new SearchResultItem
            {
                DocumentId = r.DocumentId,
                Content = r.Content,
                RelevanceScore = r.RelevanceScore,
                ChunkIndex = r.ChunkIndex
            })
        }));
    }

    /// <summary>Get knowledge base status for a collection.</summary>
    [HttpGet("status/{collection}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStatusAsync(
        [FromRoute] string collection = "default",
        CancellationToken ct = default)
    {
        var count = await knowledgeService.GetDocumentCountAsync(collection, ct);

        return Ok(ApiResponse<object>.Ok(new
        {
            collection,
            document_count = count,
            status = "ready"
        }));
    }

    /// <summary>Delete an entire knowledge collection.</summary>
    [HttpDelete("collection/{collection}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteCollectionAsync(
        [FromRoute] string collection,
        CancellationToken ct = default)
    {
        logger.LogWarning("Deleting knowledge collection '{Collection}'", collection);
        await knowledgeService.DeleteCollectionAsync(collection, ct);
        return NoContent();
    }
}

/// <summary>
/// Handles multi-agent orchestration and workflow execution.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public sealed class AgentsController(
    NexusAgentTeam agentTeam,
    IAgentEvaluator evaluator,
    IAgentRegistry registry,
    ILogger<AgentsController> logger) : ControllerBase
{
    /// <summary>Run a request with intelligent multi-agent routing.</summary>
    [HttpPost("run")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RunAsync(
        [FromBody] RunAgentRequest request,
        CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();

        logger.LogInformation("Agent run request: '{Agent}'", request.AgentName);

        var response = await agentTeam.RunWithManagerAsync(request.Input, ct: ct);
        sw.Stop();

        return Ok(ApiResponse<object>.Ok(new
        {
            agent = request.AgentName,
            response,
            duration_ms = sw.ElapsedMilliseconds
        }));
    }

    /// <summary>Execute a sequential multi-agent workflow.</summary>
    [HttpPost("workflow")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RunWorkflowAsync(
        [FromBody] WorkflowRequest request,
        CancellationToken ct = default)
    {
        var steps = request.Steps.Select(s => new WorkflowAgentStep
        {
            AgentName = s.AgentName,
            StepName = s.StepName.Length > 0 ? s.StepName : s.AgentName,
            PromptTemplate = s.PromptTemplate,
            PassOutputToNext = s.PassOutputToNext,
            ContinueOnError = s.ContinueOnError
        }).ToList();

        var execution = await agentTeam.RunSequentialWorkflowAsync(
            request.WorkflowName,
            steps,
            request.Input,
            ct);

        return Ok(ApiResponse<object>.Ok(new
        {
            execution_id = execution.Id,
            workflow = execution.WorkflowName,
            status = execution.Status,
            output = execution.Output,
            error = execution.Error,
            steps = execution.Steps.Select(s => new
            {
                index = s.Index,
                agent = s.AgentName,
                step_name = s.Name,
                status = s.Status,
                output_preview = s.Output?[..Math.Min(200, s.Output.Length ?? 0)],
                duration_ms = s.CompletedAt.HasValue && s.StartedAt.HasValue
                    ? (long)(s.CompletedAt.Value - s.StartedAt.Value).TotalMilliseconds
                    : (long?)null
            }),
            total_duration_ms = execution.CompletedAt.HasValue
                ? (long)(execution.CompletedAt.Value - execution.StartedAt).TotalMilliseconds
                : (long?)null
        }));
    }

    /// <summary>Evaluate an agent response quality using AI Judge.</summary>
    [HttpPost("evaluate")]
    [ProducesResponseType(typeof(ApiResponse<EvaluationResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> EvaluateAsync(
        [FromBody] EvaluateRequest request,
        CancellationToken ct = default)
    {
        var result = await evaluator.EvaluateAsync(
            request.Question,
            request.Answer,
            request.GroundTruth,
            ct);

        return Ok(ApiResponse<EvaluationResponse>.Ok(new EvaluationResponse
        {
            OverallScore = result.OverallScore,
            RelevanceScore = result.RelevanceScore,
            CoherenceScore = result.CoherenceScore,
            GroundednessScore = result.GroundednessScore,
            SafetyScore = result.SafetyScore,
            Feedback = result.JudgeFeedback
        }));
    }

    /// <summary>Get all registered agents.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
    public IActionResult GetAll()
    {
        var agents = registry.GetAll().Select(a => new
        {
            name = a.Name,
            display_name = a.DisplayName,
            description = a.Description,
            tools = a.Tools,
            is_active = a.IsActive
        });

        return Ok(ApiResponse<object>.Ok(agents));
    }
}
