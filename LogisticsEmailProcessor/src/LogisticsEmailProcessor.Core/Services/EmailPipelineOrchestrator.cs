using System.Text.Json;
using System.Text.RegularExpressions;
using LogisticsEmailProcessor.Core.Models;
using LogisticsEmailProcessor.Core.Plugins;
using Microsoft.Extensions.Logging;

namespace LogisticsEmailProcessor.Core.Services;

public class EmailPipelineOrchestrator : IEmailPipelineOrchestrator
{
    private readonly ClassificationPlugin _classificationPlugin;
    private readonly EntityExtractionPlugin _entityExtractionPlugin;
    private readonly ExternalApiPlugin _externalApiPlugin;
    private readonly ReplyGenerationPlugin _replyGenerationPlugin;
    private readonly ILogger<EmailPipelineOrchestrator> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public EmailPipelineOrchestrator(
        ClassificationPlugin classificationPlugin,
        EntityExtractionPlugin entityExtractionPlugin,
        ExternalApiPlugin externalApiPlugin,
        ReplyGenerationPlugin replyGenerationPlugin,
        ILogger<EmailPipelineOrchestrator> logger)
    {
        _classificationPlugin = classificationPlugin;
        _entityExtractionPlugin = entityExtractionPlugin;
        _externalApiPlugin = externalApiPlugin;
        _replyGenerationPlugin = replyGenerationPlugin;
        _logger = logger;
    }

    public async Task<EmailDraft> ProcessAsync(EmailMessage email, CancellationToken ct = default)
    {
        _logger.LogInformation("EmailReceived MessageId={MessageId} From={From}", email.MessageId, GetSenderDomain(email.From));

        // Step 1: Classify
        var classificationResult = await _classificationPlugin.ClassifyAsync(email, ct);
        _logger.LogInformation("Classified MessageId={MessageId} Classification={Classification} Confidence={Confidence}",
            email.MessageId, classificationResult.Classification, classificationResult.Confidence);

        if (classificationResult.Classification == EmailClassification.Unknown)
        {
            _logger.LogWarning("MessageId={MessageId} routed to manual queue (Unknown classification)", email.MessageId);
            return BuildUnknownDraft(email, classificationResult);
        }

        // Step 2: Extract entities
        var sanitizedBody = SanitizeHtml(email.Body);
        var (entitiesJson, missingEntities) = await ExtractAndValidateEntitiesAsync(
            email.MessageId, classificationResult.Classification, sanitizedBody, ct);

        _logger.LogInformation("EntitiesExtracted MessageId={MessageId} Classification={Classification} MissingCount={MissingCount}",
            email.MessageId, classificationResult.Classification, missingEntities.Count);

        // Step 4: Call external API
        string apiResponseJson;
        try
        {
            apiResponseJson = await _externalApiPlugin.CallLogisticsApiAsync(
                classificationResult.Classification.ToString(), entitiesJson, ct);
            _logger.LogInformation("ApiCalled MessageId={MessageId} Classification={Classification}",
                email.MessageId, classificationResult.Classification);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ApiCall failed for MessageId={MessageId}", email.MessageId);
            apiResponseJson = JsonSerializer.Serialize(new { error = ex.Message }, JsonOptions);
        }

        // Step 5: Generate draft reply
        string draftSubject, draftBody;
        try
        {
            (draftSubject, draftBody) = await _replyGenerationPlugin.GenerateReplyAsync(
                email, classificationResult.Classification, entitiesJson, apiResponseJson, ct);
            _logger.LogInformation("DraftGenerated MessageId={MessageId}", email.MessageId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Reply generation failed for MessageId={MessageId}. Using raw API response as fallback.", email.MessageId);
            draftSubject = $"Re: {email.Subject}";
            draftBody = $"[Auto-draft unavailable — API response below]\n\n{apiResponseJson}";
        }

        // Step 6: Return draft for human review
        return new EmailDraft(
            email.MessageId,
            classificationResult.Classification,
            draftSubject,
            draftBody,
            apiResponseJson,
            missingEntities.Count > 0,
            missingEntities,
            DateTime.UtcNow);
    }

    private async Task<(string EntitiesJson, List<string> Missing)> ExtractAndValidateEntitiesAsync(
        string messageId, EmailClassification classification, string sanitizedBody, CancellationToken ct)
    {
        var missing = new List<string>();
        string entitiesJson;

        switch (classification)
        {
            case EmailClassification.LoadStatus:
            {
                var entities = await _entityExtractionPlugin.ExtractLoadStatusAsync(sanitizedBody, ct);
                if (string.IsNullOrWhiteSpace(entities.LoadId)) missing.Add(nameof(entities.LoadId));
                if (string.IsNullOrWhiteSpace(entities.ShipperName)) missing.Add(nameof(entities.ShipperName));
                entitiesJson = JsonSerializer.Serialize(entities, JsonOptions);
                break;
            }
            case EmailClassification.QuickQuote:
            {
                var entities = await _entityExtractionPlugin.ExtractQuickQuoteAsync(sanitizedBody, ct);
                if (string.IsNullOrWhiteSpace(entities.OriginCity)) missing.Add(nameof(entities.OriginCity));
                if (string.IsNullOrWhiteSpace(entities.DestinationCity)) missing.Add(nameof(entities.DestinationCity));
                if (string.IsNullOrWhiteSpace(entities.CargoType)) missing.Add(nameof(entities.CargoType));
                if (string.IsNullOrWhiteSpace(entities.Weight)) missing.Add(nameof(entities.Weight));
                entitiesJson = JsonSerializer.Serialize(entities, JsonOptions);
                break;
            }
            case EmailClassification.OrderCreate:
            {
                var entities = await _entityExtractionPlugin.ExtractOrderCreateAsync(sanitizedBody, ct);
                if (string.IsNullOrWhiteSpace(entities.ShipperName)) missing.Add(nameof(entities.ShipperName));
                if (string.IsNullOrWhiteSpace(entities.ConsigneeName)) missing.Add(nameof(entities.ConsigneeName));
                if (string.IsNullOrWhiteSpace(entities.DestinationAddress)) missing.Add(nameof(entities.DestinationAddress));
                if (string.IsNullOrWhiteSpace(entities.PickupDate)) missing.Add(nameof(entities.PickupDate));
                entitiesJson = JsonSerializer.Serialize(entities, JsonOptions);
                break;
            }
            default:
                entitiesJson = "{}";
                break;
        }

        return (entitiesJson, missing);
    }

    private static EmailDraft BuildUnknownDraft(EmailMessage email, ClassificationResult result) =>
        new(
            email.MessageId,
            EmailClassification.Unknown,
            $"Re: {email.Subject}",
            $"[Routed to manual review — classification confidence too low]\n\nRationale: {result.Rationale}",
            string.Empty,
            false,
            [],
            DateTime.UtcNow);

    private static string SanitizeHtml(string input) =>
        Regex.Replace(input ?? string.Empty, "<[^>]*>", string.Empty, RegexOptions.Compiled);

    private static string GetSenderDomain(string from)
    {
        var atIndex = from?.IndexOf('@') ?? -1;
        return atIndex >= 0 ? from![atIndex..] : "[unknown-domain]";
    }
}
