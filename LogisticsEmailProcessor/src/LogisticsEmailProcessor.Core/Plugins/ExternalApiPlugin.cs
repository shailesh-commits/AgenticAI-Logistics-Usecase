using System.ComponentModel;
using System.Text.Json;
using LogisticsEmailProcessor.Core.Models;
using LogisticsEmailProcessor.Core.Models.ApiRequest;
using LogisticsEmailProcessor.Core.Services;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;

namespace LogisticsEmailProcessor.Core.Plugins;

[Description("Calls the appropriate external Logistics REST API based on email classification and extracted entities")]
public class ExternalApiPlugin
{
    private readonly ILogisticsApiService _apiService;
    private readonly ILogger<ExternalApiPlugin> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public ExternalApiPlugin(ILogisticsApiService apiService, ILogger<ExternalApiPlugin> logger)
    {
        _apiService = apiService;
        _logger = logger;
    }

    [KernelFunction("call_logistics_api")]
    [Description("Calls the appropriate external Logistics API based on classification and extracted entities. Returns JSON response.")]
    public async Task<string> CallLogisticsApiAsync(
        [Description("Email classification: LoadStatus, QuickQuote, or OrderCreate")] string classification,
        [Description("JSON string of extracted entities")] string entitiesJson,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<EmailClassification>(classification, ignoreCase: true, out var emailClassification))
        {
            _logger.LogWarning("Unknown classification '{Classification}' passed to ExternalApiPlugin", classification);
            return JsonSerializer.Serialize(new { error = $"No API available for classification: {classification}" }, JsonOptions);
        }

        _logger.LogInformation("Calling Logistics API for classification {Classification}", emailClassification);

        return emailClassification switch
        {
            EmailClassification.LoadStatus => await CallLoadStatusApiAsync(entitiesJson, cancellationToken),
            EmailClassification.QuickQuote => await CallQuickQuoteApiAsync(entitiesJson, cancellationToken),
            EmailClassification.OrderCreate => await CallOrderCreateApiAsync(entitiesJson, cancellationToken),
            _ => JsonSerializer.Serialize(new { error = "No API route defined for Unknown classification" }, JsonOptions)
        };
    }

    private async Task<string> CallLoadStatusApiAsync(string entitiesJson, CancellationToken ct)
    {
        var entities = JsonSerializer.Deserialize<Models.Entities.LoadStatusEntities>(entitiesJson, JsonOptions);
        var request = new LoadStatusApiRequest(entities?.LoadId, entities?.ShipperName);
        var response = await _apiService.GetLoadStatusAsync(request, ct);
        return JsonSerializer.Serialize(response, JsonOptions);
    }

    private async Task<string> CallQuickQuoteApiAsync(string entitiesJson, CancellationToken ct)
    {
        var entities = JsonSerializer.Deserialize<Models.Entities.QuickQuoteEntities>(entitiesJson, JsonOptions);
        var request = new QuickQuoteApiRequest(
            entities?.OriginCity,
            entities?.DestinationCity,
            entities?.CargoType,
            entities?.Weight,
            entities?.PickupDate,
            entities?.ServiceLevel);
        var response = await _apiService.GetQuickQuoteAsync(request, ct);
        return JsonSerializer.Serialize(response, JsonOptions);
    }

    private async Task<string> CallOrderCreateApiAsync(string entitiesJson, CancellationToken ct)
    {
        var entities = JsonSerializer.Deserialize<Models.Entities.OrderCreateEntities>(entitiesJson, JsonOptions);
        var request = new OrderCreateApiRequest(
            entities?.ShipperName,
            entities?.ConsigneeName,
            entities?.OriginAddress,
            entities?.DestinationAddress,
            entities?.CargoDescription,
            entities?.Weight,
            entities?.Dimensions,
            entities?.PickupDate,
            entities?.SpecialInstructions);
        var response = await _apiService.CreateOrderAsync(request, ct);
        return JsonSerializer.Serialize(response, JsonOptions);
    }
}
