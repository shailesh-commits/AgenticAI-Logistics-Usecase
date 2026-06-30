namespace LogisticsEmailProcessor.Core.Models.Entities;

public record OrderCreateEntities(
    string? ShipperName,
    string? ConsigneeName,
    string? OriginAddress,
    string? DestinationAddress,
    string? CargoDescription,
    string? Weight,
    string? Dimensions,
    string? PickupDate,
    string? SpecialInstructions
);
