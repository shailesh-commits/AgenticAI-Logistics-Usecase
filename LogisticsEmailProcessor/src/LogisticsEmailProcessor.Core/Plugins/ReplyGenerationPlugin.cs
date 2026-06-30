using LogisticsEmailProcessor.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;

namespace LogisticsEmailProcessor.Core.Plugins;

public class ReplyGenerationPlugin
{
    private readonly Kernel _kernel;
    private readonly ILogger<ReplyGenerationPlugin> _logger;

    public ReplyGenerationPlugin(Kernel kernel, ILogger<ReplyGenerationPlugin> logger)
    {
        _kernel = kernel;
        _logger = logger;
    }

    public async Task<(string Subject, string Body)> GenerateReplyAsync(
        EmailMessage originalEmail,
        EmailClassification classification,
        string entitiesJson,
        string apiResponse,
        CancellationToken ct = default)
    {
        var args = new KernelArguments
        {
            { "classification", classification.ToString() },
            { "originalEmail", $"Subject: {originalEmail.Subject}\n\n{originalEmail.Body}" },
            { "entities", entitiesJson },
            { "apiResponse", apiResponse }
        };

        try
        {
            var result = await _kernel.InvokeAsync("Logistics", "GenerateReply", args, ct);
            var text = result.GetValue<string>() ?? result.ToString() ?? string.Empty;
            return ParseReply(text, originalEmail.Subject);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Reply generation failed for MessageId={MessageId}. Falling back to raw API response.", originalEmail.MessageId);
            return ($"Re: {originalEmail.Subject}", $"API Response:\n{apiResponse}");
        }
    }

    private static (string Subject, string Body) ParseReply(string text, string originalSubject)
    {
        if (string.IsNullOrWhiteSpace(text))
            return ($"Re: {originalSubject}", string.Empty);

        var lines = text.Split('\n', 2, StringSplitOptions.None);
        if (lines.Length < 2)
            return ($"Re: {originalSubject}", text.Trim());

        var subject = lines[0].Replace("Subject:", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        var body = lines[1].Trim();

        if (string.IsNullOrWhiteSpace(subject))
            subject = $"Re: {originalSubject}";

        return (subject, body);
    }
}
