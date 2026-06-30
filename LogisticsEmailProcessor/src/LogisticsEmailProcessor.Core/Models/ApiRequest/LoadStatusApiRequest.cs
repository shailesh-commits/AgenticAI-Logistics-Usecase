namespace LogisticsEmailProcessor.Core.Models.ApiRequest;

public record LoadStatusApiRequest(
    string? LoadId,
    string? ShipperName
);
