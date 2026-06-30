namespace LogisticsEmailProcessor.Core.Models.Entities;

public record LoadStatusEntities(
    string? LoadId,
    string? ShipperName,
    string? OriginCity,
    string? DestinationCity,
    string? ExpectedDeliveryDate
);
