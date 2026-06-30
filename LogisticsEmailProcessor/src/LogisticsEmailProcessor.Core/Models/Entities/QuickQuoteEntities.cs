namespace LogisticsEmailProcessor.Core.Models.Entities;

public record QuickQuoteEntities(
    string? OriginCity,
    string? DestinationCity,
    string? CargoType,
    string? Weight,
    string? PickupDate,
    string? ServiceLevel
);
