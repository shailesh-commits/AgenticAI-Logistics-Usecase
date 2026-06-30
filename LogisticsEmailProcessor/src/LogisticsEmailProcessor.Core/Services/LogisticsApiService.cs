using System.Net.Http.Json;
using System.Text.Json;
using LogisticsEmailProcessor.Core.Configuration;
using LogisticsEmailProcessor.Core.Models.ApiRequest;
using LogisticsEmailProcessor.Core.Models.ApiResponse;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LogisticsEmailProcessor.Core.Services;

public class LogisticsApiService : ILogisticsApiService
{
    private readonly HttpClient _httpClient;
    private readonly LogisticsApiSettings _settings;
    private readonly ILogger<LogisticsApiService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public LogisticsApiService(
        HttpClient httpClient,
        IOptions<AppSettings> appSettings,
        ILogger<LogisticsApiService> logger)
    {
        _httpClient = httpClient;
        _settings = appSettings.Value.LogisticsApi;
        _logger = logger;

        _httpClient.BaseAddress = new Uri(_settings.BaseUrl);
        _httpClient.Timeout = TimeSpan.FromSeconds(_settings.TimeoutSeconds);
    }

    public async Task<LoadStatusApiResponse> GetLoadStatusAsync(LoadStatusApiRequest request, CancellationToken ct = default)
    {
        _logger.LogInformation("Calling LoadStatus API with LoadId={LoadId}", request.LoadId);

        var response = await _httpClient.PostAsJsonAsync(_settings.LoadStatusPath, request, JsonOptions, ct);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("LoadStatus API returned {StatusCode}: {Body}", (int)response.StatusCode, errorBody);
            return new LoadStatusApiResponse(
                request.LoadId, null, null, null, null, null, null,
                ErrorMessage: $"API error {(int)response.StatusCode}: {errorBody}");
        }

        return await response.Content.ReadFromJsonAsync<LoadStatusApiResponse>(JsonOptions, ct)
               ?? new LoadStatusApiResponse(request.LoadId, null, null, null, null, null, null, ErrorMessage: "Empty response from API");
    }

    public async Task<QuickQuoteApiResponse> GetQuickQuoteAsync(QuickQuoteApiRequest request, CancellationToken ct = default)
    {
        _logger.LogInformation("Calling QuickQuote API Origin={Origin} Destination={Destination}", request.OriginCity, request.DestinationCity);

        var response = await _httpClient.PostAsJsonAsync(_settings.QuickQuotePath, request, JsonOptions, ct);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("QuickQuote API returned {StatusCode}: {Body}", (int)response.StatusCode, errorBody);
            return new QuickQuoteApiResponse(
                null, request.OriginCity, request.DestinationCity, request.CargoType, request.Weight,
                request.ServiceLevel, null, null, null, null,
                ErrorMessage: $"API error {(int)response.StatusCode}: {errorBody}");
        }

        return await response.Content.ReadFromJsonAsync<QuickQuoteApiResponse>(JsonOptions, ct)
               ?? new QuickQuoteApiResponse(null, null, null, null, null, null, null, null, null, null, ErrorMessage: "Empty response from API");
    }

    public async Task<OrderCreateApiResponse> CreateOrderAsync(OrderCreateApiRequest request, CancellationToken ct = default)
    {
        _logger.LogInformation("Calling OrderCreate API Shipper={Shipper} Consignee={Consignee}", request.ShipperName, request.ConsigneeName);

        var response = await _httpClient.PostAsJsonAsync(_settings.OrderCreatePath, request, JsonOptions, ct);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("OrderCreate API returned {StatusCode}: {Body}", (int)response.StatusCode, errorBody);
            return new OrderCreateApiResponse(
                null, "Failed", null, null, null, null,
                ErrorMessage: $"API error {(int)response.StatusCode}: {errorBody}");
        }

        return await response.Content.ReadFromJsonAsync<OrderCreateApiResponse>(JsonOptions, ct)
               ?? new OrderCreateApiResponse(null, null, null, null, null, null, ErrorMessage: "Empty response from API");
    }
}
