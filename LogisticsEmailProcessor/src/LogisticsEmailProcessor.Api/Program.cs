using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using LogisticsEmailProcessor.Api.Functions;
using LogisticsEmailProcessor.Core.Configuration;
using LogisticsEmailProcessor.Core.Plugins;
using LogisticsEmailProcessor.Core.Services;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Polly;
using Polly.Extensions.Http;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(args);

// Serilog
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Application", "LogisticsEmailProcessor")
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}")
    .CreateLogger();

builder.Host.UseSerilog();

// Configuration
builder.Services.Configure<AppSettings>(builder.Configuration.GetSection("AppSettings"));

// Azure Key Vault (inject API credentials at startup)
var keyVaultUri = builder.Configuration["AppSettings:KeyVaultUri"];
if (!string.IsNullOrEmpty(keyVaultUri))
{
    var secretClient = new SecretClient(new Uri(keyVaultUri), new DefaultAzureCredential());
    builder.Services.AddSingleton(secretClient);
}

// Application Insights
builder.Services.AddApplicationInsightsTelemetry();

// Semantic Kernel
builder.Services.AddSingleton<Kernel>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<AppSettings>>().Value;
    var loggerFactory = sp.GetRequiredService<ILoggerFactory>();

    var kernelBuilder = Kernel.CreateBuilder();
    kernelBuilder.Services.AddSingleton(loggerFactory);

    kernelBuilder.AddAzureOpenAIChatCompletion(
        deploymentName: settings.AzureOpenAI.DeploymentName,
        endpoint: settings.AzureOpenAI.Endpoint,
        credentials: new DefaultAzureCredential());

    var kernel = kernelBuilder.Build();

    var promptsPath = Path.Combine(AppContext.BaseDirectory, "Prompts");
    kernel.ImportPluginFromPromptDirectory(promptsPath, "Logistics");

    return kernel;
});

// Register ExternalApiPlugin as SK plugin on the kernel (after DI wiring)
builder.Services.AddSingleton<ExternalApiPlugin>();

// HTTP client for external Logistics API with retry policy
static IAsyncPolicy<HttpResponseMessage> GetRetryPolicy() =>
    HttpPolicyExtensions
        .HandleTransientHttpError()
        .WaitAndRetryAsync(
            retryCount: 3,
            sleepDurationProvider: attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)),
            onRetry: (outcome, timespan, attempt, _) =>
                Log.Warning("Logistics API retry {Attempt} after {Delay}s. Reason: {Reason}",
                    attempt, timespan.TotalSeconds, outcome.Exception?.Message ?? outcome.Result?.StatusCode.ToString()));

builder.Services.AddHttpClient<ILogisticsApiService, LogisticsApiService>()
    .AddPolicyHandler(GetRetryPolicy());

// Core plugins and services
builder.Services.AddScoped<ClassificationPlugin>();
builder.Services.AddScoped<EntityExtractionPlugin>();
builder.Services.AddScoped<ReplyGenerationPlugin>();
builder.Services.AddScoped<IEmailPipelineOrchestrator, EmailPipelineOrchestrator>();
builder.Services.AddSingleton<HumanReviewService>();

var app = builder.Build();

// Register ExternalApiPlugin with the kernel (native function plugin)
var kernel = app.Services.GetRequiredService<Kernel>();
var externalApiPlugin = app.Services.GetRequiredService<ExternalApiPlugin>();
kernel.Plugins.AddFromObject(externalApiPlugin, "ExternalApi");

app.UseSerilogRequestLogging();

// API endpoints
var emailGroup = app.MapGroup("/api/email");

emailGroup.MapPost("/process", ProcessEmailFunction.ProcessEmailAsync)
    .WithName("ProcessEmail")
    .WithSummary("Process an inbound logistics email through the full pipeline");

emailGroup.MapGet("/pending", ProcessEmailFunction.GetPendingDraftsAsync)
    .WithName("GetPendingDrafts")
    .WithSummary("Retrieve all drafts pending human review");

emailGroup.MapPost("/{messageId}/review", ProcessEmailFunction.SubmitReviewAsync)
    .WithName("SubmitReview")
    .WithSummary("Submit a human review decision for a draft");

app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTime.UtcNow }))
    .WithName("HealthCheck");

app.Run();

public partial class Program { }
