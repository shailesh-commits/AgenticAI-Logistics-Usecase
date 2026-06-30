using LogisticsEmailProcessor.Core.Models;
using LogisticsEmailProcessor.Core.Services;

namespace LogisticsEmailProcessor.Api.Functions;

public static class ProcessEmailFunction
{
    /// <summary>
    /// POST /api/email/process
    /// Accepts an inbound email, runs the full pipeline, stores the draft for review, and returns it.
    /// </summary>
    public static async Task<IResult> ProcessEmailAsync(
        EmailMessage email,
        IEmailPipelineOrchestrator orchestrator,
        HumanReviewService reviewService,
        ILogger<ProcessEmailFunction> logger,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email.MessageId) || string.IsNullOrWhiteSpace(email.Body))
            return Results.BadRequest(new { error = "MessageId and Body are required." });

        logger.LogInformation("Processing email MessageId={MessageId}", email.MessageId);

        EmailDraft draft;
        try
        {
            draft = await orchestrator.ProcessAsync(email, ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Pipeline failed for MessageId={MessageId}", email.MessageId);
            return Results.Problem(
                detail: $"Pipeline processing failed: {ex.Message}",
                statusCode: StatusCodes.Status500InternalServerError);
        }

        // If Unknown classification, pipeline already returned a manual-queue draft — still store it
        _ = reviewService.SubmitForReviewAsync(draft, ct);

        logger.LogInformation("Draft ready for review. MessageId={MessageId} Classification={Classification} HasMissingEntities={HasMissing}",
            draft.MessageId, draft.Classification, draft.HasMissingEntities);

        return Results.Ok(new ProcessEmailResponse(
            draft.MessageId,
            draft.Classification.ToString(),
            draft.DraftSubject,
            draft.DraftBody,
            draft.HasMissingEntities,
            draft.MissingEntityNames,
            draft.GeneratedAt));
    }

    /// <summary>
    /// GET /api/email/pending
    /// Returns all email drafts currently awaiting human review.
    /// </summary>
    public static async Task<IResult> GetPendingDraftsAsync(
        HumanReviewService reviewService,
        CancellationToken ct)
    {
        var drafts = await reviewService.GetPendingDraftsAsync(ct);
        return Results.Ok(drafts);
    }

    /// <summary>
    /// POST /api/email/{messageId}/review
    /// Accepts a reviewer's decision, resolves the pending review task, and logs it.
    /// </summary>
    public static async Task<IResult> SubmitReviewAsync(
        string messageId,
        ReviewDecisionRequest request,
        HumanReviewService reviewService,
        ILogger<ProcessEmailFunction> logger,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.FinalBody))
            return Results.BadRequest(new { error = "FinalBody is required." });

        if (!Enum.TryParse<ReviewAction>(request.Action, ignoreCase: true, out var action))
            return Results.BadRequest(new { error = $"Invalid action '{request.Action}'. Valid values: Approved, EditedAndApproved, Rejected." });

        var decision = new ReviewDecision(
            messageId,
            action,
            request.FinalBody,
            request.ReviewerNotes ?? string.Empty,
            DateTime.UtcNow);

        await reviewService.CompleteReviewAsync(decision, ct);

        logger.LogInformation("Review decision recorded. MessageId={MessageId} Action={Action}", messageId, action);

        return Results.Ok(new { messageId, action = action.ToString(), reviewedAt = decision.ReviewedAt });
    }
}

public record ProcessEmailResponse(
    string MessageId,
    string Classification,
    string DraftSubject,
    string DraftBody,
    bool HasMissingEntities,
    List<string> MissingEntityNames,
    DateTime GeneratedAt
);

public record ReviewDecisionRequest(
    string Action,
    string FinalBody,
    string? ReviewerNotes
);
