using System.Collections.Concurrent;
using LogisticsEmailProcessor.Core.Models;
using Microsoft.Extensions.Logging;

namespace LogisticsEmailProcessor.Core.Services;

public class HumanReviewService
{
    private readonly ILogger<HumanReviewService> _logger;

    private readonly ConcurrentDictionary<string, EmailDraft> _pendingDrafts = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<ReviewDecision>> _pendingReviews = new();

    public HumanReviewService(ILogger<HumanReviewService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Stores the draft and returns a Task that resolves once a reviewer submits a decision.
    /// The calling API endpoint can fire-and-forget this task or await it with a timeout.
    /// </summary>
    public Task<ReviewDecision> SubmitForReviewAsync(EmailDraft draft, CancellationToken ct = default)
    {
        _pendingDrafts[draft.MessageId] = draft;

        var tcs = new TaskCompletionSource<ReviewDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingReviews[draft.MessageId] = tcs;

        ct.Register(() =>
        {
            if (_pendingReviews.TryRemove(draft.MessageId, out var pending))
                pending.TrySetCanceled(ct);
        });

        _logger.LogInformation("Draft submitted for review. MessageId={MessageId}", draft.MessageId);
        return tcs.Task;
    }

    /// <summary>
    /// Called by the review API endpoint to complete the pending review task.
    /// </summary>
    public async Task CompleteReviewAsync(ReviewDecision decision, CancellationToken ct = default)
    {
        if (_pendingReviews.TryRemove(decision.MessageId, out var tcs))
        {
            tcs.TrySetResult(decision);
        }

        _pendingDrafts.TryRemove(decision.MessageId, out _);
        await LogDecisionAsync(decision, ct);
    }

    public Task<IEnumerable<EmailDraft>> GetPendingDraftsAsync(CancellationToken ct = default)
    {
        return Task.FromResult<IEnumerable<EmailDraft>>(_pendingDrafts.Values.ToList());
    }

    public Task LogDecisionAsync(ReviewDecision decision, CancellationToken ct = default)
    {
        _logger.LogInformation(
            "ReviewCompleted MessageId={MessageId} Action={Action} ReviewedAt={ReviewedAt}",
            decision.MessageId, decision.Action, decision.ReviewedAt);

        return Task.CompletedTask;
    }
}
