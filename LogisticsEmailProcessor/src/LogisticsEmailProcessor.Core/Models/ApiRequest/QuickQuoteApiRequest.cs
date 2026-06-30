namespace LogisticsEmailProcessor.Core.Models.ApiRequest;

public record QuickQuoteApiRequest(
    string? OriginCity,
    string? DestinationCity,
    string? CargoType,
    string? Weight,
    string? PickupDate,
    string? ServiceLevel
);
