namespace LogisticsEmailProcessor.Core.Models;

public enum ReviewAction { Approved, EditedAndApproved, Rejected }

public record ReviewDecision(
    string MessageId,
    ReviewAction Action,
    string FinalBody,
    string ReviewerNotes,
    DateTime ReviewedAt
);
