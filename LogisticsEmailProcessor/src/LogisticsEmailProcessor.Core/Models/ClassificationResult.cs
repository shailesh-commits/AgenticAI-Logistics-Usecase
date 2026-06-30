namespace LogisticsEmailProcessor.Core.Models;

public enum EmailClassification
{
    LoadStatus,
    QuickQuote,
    OrderCreate,
    Unknown
}

public record ClassificationResult(
    EmailClassification Classification,
    double Confidence,
    string Rationale
);
