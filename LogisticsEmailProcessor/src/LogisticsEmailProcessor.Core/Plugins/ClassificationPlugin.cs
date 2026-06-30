using System.Text.Json;
using System.Text.RegularExpressions;
using LogisticsEmailProcessor.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;

namespace LogisticsEmailProcessor.Core.Plugins;

public class ClassificationPlugin
{
    private readonly Kernel _kernel;
    private readonly ILogger<ClassificationPlugin> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public ClassificationPlugin(Kernel kernel, ILogger<ClassificationPlugin> logger)
    {
        _kernel = kernel;
        _logger = logger;
    }

    public async Task<ClassificationResult> ClassifyAsync(EmailMessage email, CancellationToken ct = default)
    {
        var sanitizedBody = SanitizeHtml(email.Body);

        var args = new KernelArguments
        {
            { "subject", email.Subject },
            { "body", sanitizedBody }
        };

        string rawResult;
        try
        {
            var functionResult = await _kernel.InvokeAsync("Logistics", "ClassifyEmail", args, ct);
            rawResult = functionResult.GetValue<string>() ?? functionResult.ToString() ?? "{}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LLM classification call failed for MessageId={MessageId}", email.MessageId);
            return new ClassificationResult(EmailClassification.Unknown, 0.0, $"Classification error: {ex.Message}");
        }

        return ParseClassificationResult(rawResult, email.MessageId);
    }

    private ClassificationResult ParseClassificationResult(string json, string messageId)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var classificationStr = root.TryGetProperty("classification", out var c) ? c.GetString() ?? "Unknown" : "Unknown";
            var confidence = root.TryGetProperty("confidence", out var conf) ? conf.GetDouble() : 0.0;
            var rationale = root.TryGetProperty("rationale", out var r) ? r.GetString() ?? string.Empty : string.Empty;

            var classification = Enum.TryParse<EmailClassification>(classificationStr, ignoreCase: true, out var parsed)
                ? parsed
                : EmailClassification.Unknown;

            return new ClassificationResult(classification, confidence, rationale);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed to parse classification JSON for MessageId={MessageId}. Raw: {Raw}", messageId, json);
            return new ClassificationResult(EmailClassification.Unknown, 0.0, "Failed to parse classification response");
        }
    }

    private static string SanitizeHtml(string input) =>
        Regex.Replace(input ?? string.Empty, "<[^>]*>", string.Empty, RegexOptions.Compiled);
}
