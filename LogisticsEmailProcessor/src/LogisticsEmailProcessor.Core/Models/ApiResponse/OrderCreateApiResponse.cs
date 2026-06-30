namespace LogisticsEmailProcessor.Core.Models.ApiResponse;

public record OrderCreateApiResponse(
    string? OrderId,
    string? Status,
    string? PickupDate,
    string? EstimatedDeliveryDate,
    string? TrackingNumber,
    string? Message,
    string? ErrorMessage = null
);
