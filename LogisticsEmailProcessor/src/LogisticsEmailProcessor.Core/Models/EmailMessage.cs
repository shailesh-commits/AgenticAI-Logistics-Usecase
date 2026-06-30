namespace LogisticsEmailProcessor.Core.Models;

public record EmailMessage(
    string MessageId,
    string From,
    string To,
    string Subject,
    string Body,
    DateTime ReceivedAt
);
