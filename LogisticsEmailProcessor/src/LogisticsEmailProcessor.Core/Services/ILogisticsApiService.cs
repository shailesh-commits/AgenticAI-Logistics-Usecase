using LogisticsEmailProcessor.Core.Models.ApiRequest;
using LogisticsEmailProcessor.Core.Models.ApiResponse;

namespace LogisticsEmailProcessor.Core.Services;

public interface ILogisticsApiService
{
    Task<LoadStatusApiResponse> GetLoadStatusAsync(LoadStatusApiRequest request, CancellationToken ct = default);
    Task<QuickQuoteApiResponse> GetQuickQuoteAsync(QuickQuoteApiRequest request, CancellationToken ct = default);
    Task<OrderCreateApiResponse> CreateOrderAsync(OrderCreateApiRequest request, CancellationToken ct = default);
}
