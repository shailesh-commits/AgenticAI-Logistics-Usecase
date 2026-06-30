using FluentAssertions;
using LogisticsEmailProcessor.Core.Models;
using LogisticsEmailProcessor.Core.Plugins;
using LogisticsEmailProcessor.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel;
using Moq;

namespace LogisticsEmailProcessor.Core.Tests;

public class OrchestratorTests
{
    private static readonly EmailMessage LoadStatusEmail = new(
        MessageId: "msg-100",
        From: "ops@acme.com",
        To: "support@logistics.com",
        Subject: "Status of load LD-99001",
        Body: "Please provide current status for load LD-99001. Shipper: Acme Corp. Route: Chicago to Dallas.",
        ReceivedAt: DateTime.UtcNow);

    private static readonly EmailMessage OrderEmailMissingDestination = new(
        MessageId: "msg-200",
        From: "sales@beta.com",
        To: "support@logistics.com",
        Subject: "New order request",
        Body: "We want to create a shipment for 300 kg industrial goods. Shipper: Beta LLC.",
        ReceivedAt: DateTime.UtcNow);

    private static readonly EmailMessage UnknownEmail = new(
        MessageId: "msg-300",
        From: "random@user.com",
        To: "support@logistics.com",
        Subject: "Hello",
        Body: "Just checking in.",
        ReceivedAt: DateTime.UtcNow);

    [Fact]
    public async Task ProcessAsync_LoadStatusEmail_ReturnsPopulatedDraft()
    {
        var (orchestrator, _) = BuildOrchestrator(
            classifyJson: """{"classification":"LoadStatus","confidence":0.97,"rationale":"Tracking inquiry"}""",
            extractJson: """{"loadId":"LD-99001","shipperName":"Acme Corp","originCity":"Chicago","destinationCity":"Dallas","expectedDeliveryDate":null}""",
            apiResponse: """{"loadId":"LD-99001","currentStatus":"In Transit","currentLocation":"St. Louis, MO","estimatedDeliveryDate":"2025-02-18"}""",
            replyText: "Re: Status of load LD-99001\n\nDear Acme Corp,\n\nYour load LD-99001 is currently In Transit at St. Louis, MO.");

        var draft = await orchestrator.ProcessAsync(LoadStatusEmail);

        draft.MessageId.Should().Be("msg-100");
        draft.Classification.Should().Be(EmailClassification.LoadStatus);
        draft.DraftBody.Should().NotBeEmpty();
        draft.HasMissingEntities.Should().BeFalse();
    }

    [Fact]
    public async Task ProcessAsync_UnknownEmail_SkipsApiCallAndReturnsManualQueueDraft()
    {
        var (orchestrator, apiServiceMock) = BuildOrchestrator(
            classifyJson: """{"classification":"Unknown","confidence":0.2,"rationale":"Ambiguous email"}""",
            extractJson: "{}",
            apiResponse: "{}",
            replyText: "Re: Hello\n\nWe will get back to you.");

        var draft = await orchestrator.ProcessAsync(UnknownEmail);

        draft.Classification.Should().Be(EmailClassification.Unknown);
        draft.DraftBody.Should().Contain("manual review");
        apiServiceMock.Verify(s => s.GetLoadStatusAsync(It.IsAny<Models.ApiRequest.LoadStatusApiRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessAsync_OrderEmailMissingDestination_FlagsMissingEntities()
    {
        var (orchestrator, _) = BuildOrchestrator(
            classifyJson: """{"classification":"OrderCreate","confidence":0.91,"rationale":"New order request"}""",
            extractJson: """{"shipperName":"Beta LLC","consigneeName":null,"originAddress":null,"destinationAddress":null,"cargoDescription":"industrial goods","weight":"300 kg","dimensions":null,"pickupDate":null,"specialInstructions":null}""",
            apiResponse: """{"orderId":null,"status":"Pending","message":"Missing required fields"}""",
            replyText: "Re: New order request\n\nDear Beta LLC,\n\nWe are missing the destination address.");

        var draft = await orchestrator.ProcessAsync(OrderEmailMissingDestination);

        draft.Classification.Should().Be(EmailClassification.OrderCreate);
        draft.HasMissingEntities.Should().BeTrue();
        draft.MissingEntityNames.Should().Contain("DestinationAddress");
    }

    [Fact]
    public async Task ProcessAsync_ApiCallFails_SurfacesErrorInDraft()
    {
        var apiServiceMock = new Mock<ILogisticsApiService>();
        apiServiceMock
            .Setup(s => s.GetLoadStatusAsync(It.IsAny<Models.ApiRequest.LoadStatusApiRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Connection refused"));

        var kernel = BuildKernelWithMultipleFunctions(
            classifyJson: """{"classification":"LoadStatus","confidence":0.97,"rationale":"Tracking"}""",
            extractJson: """{"loadId":"LD-99001","shipperName":"Acme Corp","originCity":"Chicago","destinationCity":"Dallas","expectedDeliveryDate":null}""",
            replyText: "Re: Status of load LD-99001\n\n[Auto-draft unavailable]");

        var orchestrator = new EmailPipelineOrchestrator(
            new ClassificationPlugin(kernel, NullLogger<ClassificationPlugin>.Instance),
            new EntityExtractionPlugin(kernel, NullLogger<EntityExtractionPlugin>.Instance),
            new ExternalApiPlugin(apiServiceMock.Object, NullLogger<ExternalApiPlugin>.Instance),
            new ReplyGenerationPlugin(kernel, NullLogger<ReplyGenerationPlugin>.Instance),
            NullLogger<EmailPipelineOrchestrator>.Instance);

        var draft = await orchestrator.ProcessAsync(LoadStatusEmail);

        draft.ApiResponseSummary.Should().Contain("error");
    }

    [Fact]
    public async Task ProcessAsync_PipelineCompletesWithinTenSeconds()
    {
        var (orchestrator, _) = BuildOrchestrator(
            classifyJson: """{"classification":"LoadStatus","confidence":0.97,"rationale":"Tracking"}""",
            extractJson: """{"loadId":"LD-99001","shipperName":"Acme Corp","originCity":"Chicago","destinationCity":"Dallas","expectedDeliveryDate":null}""",
            apiResponse: """{"loadId":"LD-99001","currentStatus":"Delivered"}""",
            replyText: "Re: Status\n\nYour shipment has been delivered.");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        await orchestrator.ProcessAsync(LoadStatusEmail);
        sw.Stop();

        sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10),
            "end-to-end pipeline must complete in under 10 seconds per NFR");
    }

    private static (EmailPipelineOrchestrator Orchestrator, Mock<ILogisticsApiService> ApiMock) BuildOrchestrator(
        string classifyJson, string extractJson, string apiResponse, string replyText)
    {
        var kernel = BuildKernelWithMultipleFunctions(classifyJson, extractJson, replyText);

        var apiServiceMock = new Mock<ILogisticsApiService>();
        apiServiceMock
            .Setup(s => s.GetLoadStatusAsync(It.IsAny<Models.ApiRequest.LoadStatusApiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(System.Text.Json.JsonSerializer.Deserialize<Models.ApiResponse.LoadStatusApiResponse>(apiResponse, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!);
        apiServiceMock
            .Setup(s => s.CreateOrderAsync(It.IsAny<Models.ApiRequest.OrderCreateApiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(System.Text.Json.JsonSerializer.Deserialize<Models.ApiResponse.OrderCreateApiResponse>(apiResponse, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!);

        var orchestrator = new EmailPipelineOrchestrator(
            new ClassificationPlugin(kernel, NullLogger<ClassificationPlugin>.Instance),
            new EntityExtractionPlugin(kernel, NullLogger<EntityExtractionPlugin>.Instance),
            new ExternalApiPlugin(apiServiceMock.Object, NullLogger<ExternalApiPlugin>.Instance),
            new ReplyGenerationPlugin(kernel, NullLogger<ReplyGenerationPlugin>.Instance),
            NullLogger<EmailPipelineOrchestrator>.Instance);

        return (orchestrator, apiServiceMock);
    }

    private static Kernel BuildKernelWithMultipleFunctions(string classifyJson, string extractJson, string replyText)
    {
        var kernelBuilder = Kernel.CreateBuilder();
        kernelBuilder.Plugins.AddFromFunctions("Logistics",
            KernelFunctionFactory.CreateFromMethod((string subject, string body) => classifyJson, "ClassifyEmail"),
            KernelFunctionFactory.CreateFromMethod((string body) => extractJson, "ExtractLoadStatus"),
            KernelFunctionFactory.CreateFromMethod((string body) => extractJson, "ExtractQuickQuote"),
            KernelFunctionFactory.CreateFromMethod((string body) => extractJson, "ExtractOrderCreate"),
            KernelFunctionFactory.CreateFromMethod(
                (string classification, string originalEmail, string entities, string apiResponse) => replyText,
                "GenerateReply"));
        return kernelBuilder.Build();
    }
}
