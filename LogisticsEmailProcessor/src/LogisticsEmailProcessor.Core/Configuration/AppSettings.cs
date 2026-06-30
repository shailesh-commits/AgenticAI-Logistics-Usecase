namespace LogisticsEmailProcessor.Core.Configuration;

public class AppSettings
{
    public AzureOpenAISettings AzureOpenAI { get; set; } = new();
    public LogisticsApiSettings LogisticsApi { get; set; } = new();
    public PipelineSettings Pipeline { get; set; } = new();
}

public class AzureOpenAISettings
{
    public string Endpoint { get; set; } = string.Empty;
    public string DeploymentName { get; set; } = string.Empty;
    // API Key sourced from Azure Key Vault at runtime; not stored here
}

public class LogisticsApiSettings
{
    public string BaseUrl { get; set; } = string.Empty;
    public string LoadStatusPath { get; set; } = "/api/loads/status";
    public string QuickQuotePath { get; set; } = "/api/quotes/quick";
    public string OrderCreatePath { get; set; } = "/api/orders/create";
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxRetries { get; set; } = 3;
}

public class PipelineSettings
{
    public double UnknownClassificationThreshold { get; set; } = 0.5;
    public bool EnableHumanReview { get; set; } = true;
}
