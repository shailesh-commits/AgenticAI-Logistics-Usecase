using LogisticsEmailProcessor.Core.Models;

namespace LogisticsEmailProcessor.Core.Services;

public interface IEmailPipelineOrchestrator
{
    Task<EmailDraft> ProcessAsync(EmailMessage email, CancellationToken ct = default);
}
