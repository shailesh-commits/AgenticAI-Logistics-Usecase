namespace LogisticsEmailProcessor.Core.Models.ApiRequest;

public record OrderCreateApiRequest(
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
