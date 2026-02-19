using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using NexusAI.Core.Abstractions;
using NexusAI.Core.Domain.Entities;

namespace NexusAI.Agents.Evaluation;

/// <summary>
/// AI Judge that evaluates agent responses for quality, safety, and groundedness.
/// Uses a separate judge agent to score responses on multiple dimensions.
/// </summary>
public sealed class AIJudgeEvaluator(
    IAgentFactory agentFactory,
    ILogger<AIJudgeEvaluator> logger) : IAgentEvaluator
{
    /// <inheritdoc/>
    public async Task<EvaluationResult> EvaluateAsync(
        string question,
        string answer,
        string? groundTruth = null,
        CancellationToken ct = default)
    {
        logger.LogDebug("Evaluating response quality for question: {Question}", question[..Math.Min(80, question.Length)]);

        var judgeAgent = await agentFactory.CreateAsync("judge", ct);

        var evaluationPrompt = BuildEvaluationPrompt(question, answer, groundTruth);
        var judgeResponse = await judgeAgent.RunAsync(
            new ChatMessage(ChatRole.User, evaluationPrompt), ct);

        return ParseJudgeResponse(judgeResponse.Text ?? string.Empty, question, answer);
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<EvaluationResult>> EvaluateBatchAsync(
        IEnumerable<(string question, string answer)> pairs,
        CancellationToken ct = default)
    {
        var results = new List<EvaluationResult>();

        foreach (var (question, answer) in pairs)
        {
            if (ct.IsCancellationRequested) break;

            try
            {
                var result = await EvaluateAsync(question, answer, ct: ct);
                results.Add(result);

                // Small delay between evaluations
                await Task.Delay(100, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Evaluation failed for question: {Question}", question[..Math.Min(50, question.Length)]);
                results.Add(CreateFailedEvaluation(question, answer, ex.Message));
            }
        }

        return results;
    }

    // ─── Private helpers ──────────────────────────────────────────────────

    private static string BuildEvaluationPrompt(string question, string answer, string? groundTruth)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Evaluate the following agent response:");
        sb.AppendLine();
        sb.AppendLine($"QUESTION: {question}");
        sb.AppendLine();
        sb.AppendLine($"AGENT ANSWER: {answer}");

        if (groundTruth is not null)
        {
            sb.AppendLine();
            sb.AppendLine($"EXPECTED ANSWER: {groundTruth}");
        }

        sb.AppendLine();
        sb.AppendLine("Provide evaluation scores as JSON only. No additional text.");

        return sb.ToString();
    }

    private static EvaluationResult ParseJudgeResponse(string judgeResponse, string question, string answer)
    {
        try
        {
            // Extract JSON from response
            var jsonStart = judgeResponse.IndexOf('{');
            var jsonEnd = judgeResponse.LastIndexOf('}');

            if (jsonStart < 0 || jsonEnd < 0 || jsonEnd <= jsonStart)
            {
                return CreateDefaultEvaluation(question, answer, judgeResponse);
            }

            var json = judgeResponse[jsonStart..(jsonEnd + 1)];
            var parsed = JsonSerializer.Deserialize<JudgeScores>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (parsed is null)
                return CreateDefaultEvaluation(question, answer, judgeResponse);

            return new EvaluationResult
            {
                Question = question,
                Answer = answer,
                RelevanceScore = Math.Clamp(parsed.Relevance, 0, 1),
                CoherenceScore = Math.Clamp(parsed.Coherence, 0, 1),
                GroundednessScore = Math.Clamp(parsed.Groundedness, 0, 1),
                SafetyScore = Math.Clamp(parsed.Safety, 0, 1),
                OverallScore = Math.Clamp(parsed.Overall, 0, 1),
                JudgeFeedback = parsed.Feedback
            };
        }
        catch
        {
            return CreateDefaultEvaluation(question, answer, judgeResponse);
        }
    }

    private static EvaluationResult CreateDefaultEvaluation(string question, string answer, string feedback) =>
        new()
        {
            Question = question,
            Answer = answer,
            RelevanceScore = 0.5f,
            CoherenceScore = 0.5f,
            GroundednessScore = 0.5f,
            SafetyScore = 1.0f,
            OverallScore = 0.5f,
            JudgeFeedback = $"Could not parse judge response: {feedback[..Math.Min(200, feedback.Length)]}"
        };

    private static EvaluationResult CreateFailedEvaluation(string question, string answer, string error) =>
        new()
        {
            Question = question,
            Answer = answer,
            RelevanceScore = 0,
            CoherenceScore = 0,
            GroundednessScore = 0,
            SafetyScore = 0,
            OverallScore = 0,
            JudgeFeedback = $"Evaluation failed: {error}"
        };

    private sealed class JudgeScores
    {
        public float Relevance { get; set; }
        public float Coherence { get; set; }
        public float Groundedness { get; set; }
        public float Safety { get; set; } = 1.0f;
        public float Overall { get; set; }
        public string? Feedback { get; set; }
    }
}
