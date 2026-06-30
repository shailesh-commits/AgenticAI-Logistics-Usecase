namespace LogisticsEmailProcessor.Core.Models;

public record EmailDraft(
    string MessageId,
    EmailClassification Classification,
    string DraftSubject,
    string DraftBody,
    string ApiResponseSummary,
    bool HasMissingEntities,
    List<string> MissingEntityNames,
    DateTime GeneratedAt
);
