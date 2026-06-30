namespace LogisticsEmailProcessor.Core.Models.ApiResponse;

public record QuickQuoteApiResponse(
    string? QuoteId,
    string? OriginCity,
    string? DestinationCity,
    string? CargoType,
    string? Weight,
    string? ServiceLevel,
    decimal? EstimatedRate,
    string? Currency,
    string? ValidUntil,
    int? TransitDays,
    string? ErrorMessage = null
);
