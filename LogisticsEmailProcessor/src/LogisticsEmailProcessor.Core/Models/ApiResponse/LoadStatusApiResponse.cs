namespace LogisticsEmailProcessor.Core.Models.ApiResponse;

public record LoadStatusApiResponse(
    string? LoadId,
    string? CurrentStatus,
    string? CurrentLocation,
    string? EstimatedDeliveryDate,
    string? LastUpdated,
    string? CarrierName,
    List<TrackingEvent>? TrackingEvents,
    string? ErrorMessage = null
);

public record TrackingEvent(
    string Timestamp,
    string Location,
    string Status,
    string? Notes
);
