using System.Text.Json;
using LogisticsEmailProcessor.Core.Models.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;

namespace LogisticsEmailProcessor.Core.Plugins;

public class EntityExtractionPlugin
{
    private readonly Kernel _kernel;
    private readonly ILogger<EntityExtractionPlugin> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public EntityExtractionPlugin(Kernel kernel, ILogger<EntityExtractionPlugin> logger)
    {
        _kernel = kernel;
        _logger = logger;
    }

    public async Task<LoadStatusEntities> ExtractLoadStatusAsync(string body, CancellationToken ct = default)
    {
        var json = await InvokeExtractionAsync("ExtractLoadStatus", body, ct);
        return DeserializeOrDefault(json, new LoadStatusEntities(null, null, null, null, null));
    }

    public async Task<QuickQuoteEntities> ExtractQuickQuoteAsync(string body, CancellationToken ct = default)
    {
        var json = await InvokeExtractionAsync("ExtractQuickQuote", body, ct);
        return DeserializeOrDefault(json, new QuickQuoteEntities(null, null, null, null, null, null));
    }

    public async Task<OrderCreateEntities> ExtractOrderCreateAsync(string body, CancellationToken ct = default)
    {
        var json = await InvokeExtractionAsync("ExtractOrderCreate", body, ct);
        return DeserializeOrDefault(json, new OrderCreateEntities(null, null, null, null, null, null, null, null, null));
    }

    private async Task<string> InvokeExtractionAsync(string functionName, string body, CancellationToken ct)
    {
        var args = new KernelArguments { { "body", body } };

        try
        {
            var result = await _kernel.InvokeAsync("Logistics", functionName, args, ct);
            return result.GetValue<string>() ?? result.ToString() ?? "{}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Entity extraction failed for function {FunctionName}. Retrying once.", functionName);

            try
            {
                var retryResult = await _kernel.InvokeAsync("Logistics", functionName, args, ct);
                return retryResult.GetValue<string>() ?? retryResult.ToString() ?? "{}";
            }
            catch (Exception retryEx)
            {
                _logger.LogError(retryEx, "Entity extraction retry also failed for function {FunctionName}. Returning empty.", functionName);
                return "{}";
            }
        }
    }

    private T DeserializeOrDefault<T>(string json, T fallback)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions) ?? fallback;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed to deserialize entity JSON: {Json}", json);
            return fallback;
        }
    }
}
