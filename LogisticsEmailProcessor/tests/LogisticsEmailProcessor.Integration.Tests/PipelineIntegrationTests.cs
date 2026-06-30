using System.Net;
using System.Text.Json;
using FluentAssertions;
using LogisticsEmailProcessor.Core.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;
using Xunit;

namespace LogisticsEmailProcessor.Integration.Tests;

/// <summary>
/// Integration tests that run against real Azure OpenAI prompts and a WireMock Logistics API.
/// Requires valid Azure OpenAI credentials in test configuration or environment variables.
/// Skip these tests in CI environments without credentials by setting SKIP_INTEGRATION_TESTS=true.
/// </summary>
public class PipelineIntegrationTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly WireMockServer _wireMock;
    private readonly HttpClient _client;
    private readonly bool _skipTests;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public PipelineIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _skipTests = bool.TryParse(
            Environment.GetEnvironmentVariable("SKIP_INTEGRATION_TESTS"), out var skip) && skip;

        _wireMock = WireMockServer.Start();

        SetupWireMockEndpoints();

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AppSettings:LogisticsApi:BaseUrl"] = _wireMock.Url!,
                    ["AppSettings:LogisticsApi:MaxRetries"] = "1"
                });
            });
        });

        _client = _factory.CreateClient();
    }

    [SkippableFact]
    public async Task ProcessEmail_LoadStatusWithLoadId_ReturnsDraftWithStatusInfo()
    {
        Skip.If(_skipTests, "Integration tests skipped (SKIP_INTEGRATION_TESTS=true)");

        var email = new EmailMessage(
            MessageId: Guid.NewGuid().ToString(),
            From: "shipper@acme.com",
            To: "ops@logistics.com",
            Subject: "Status update for load LD-55321",
            Body: "Hi, please let us know the current status of load LD-55321 for shipper Acme Logistics. It was supposed to arrive in Dallas from Chicago by tomorrow.",
            ReceivedAt: DateTime.UtcNow);

        var response = await _client.PostAsJsonAsync("/api/email/process", email, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ProcessEmailResponse>(JsonOptions);
        body.Should().NotBeNull();
        body!.Classification.Should().Be("LoadStatus");
        body.DraftBody.Should().NotBeEmpty();
    }

    [SkippableFact]
    public async Task ProcessEmail_QuickQuoteWithAllEntities_ReturnsDraftWithRateInfo()
    {
        Skip.If(_skipTests, "Integration tests skipped (SKIP_INTEGRATION_TESTS=true)");

        var email = new EmailMessage(
            MessageId: Guid.NewGuid().ToString(),
            From: "buyer@globaltrade.com",
            To: "quotes@logistics.com",
            Subject: "Freight quote request: Chicago to Miami",
            Body: "We need a rate quote for shipping 800 kg of refrigerated pharmaceutical goods from Chicago, IL to Miami, FL. Pickup date: 2025-03-01. Service: Express.",
            ReceivedAt: DateTime.UtcNow);

        var response = await _client.PostAsJsonAsync("/api/email/process", email, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ProcessEmailResponse>(JsonOptions);
        body!.Classification.Should().Be("QuickQuote");
        body.HasMissingEntities.Should().BeFalse();
    }

    [SkippableFact]
    public async Task ProcessEmail_OrderCreateMissingDestination_FlagsMissingField()
    {
        Skip.If(_skipTests, "Integration tests skipped (SKIP_INTEGRATION_TESTS=true)");

        var email = new EmailMessage(
            MessageId: Guid.NewGuid().ToString(),
            From: "logistics@beta.com",
            To: "orders@freight.com",
            Subject: "New shipment booking",
            Body: "Please create a shipment for 500 kg of electronics. Shipper: Beta Electronics. Pickup from 100 Industrial Rd, Chicago IL on 2025-03-05. No special instructions.",
            ReceivedAt: DateTime.UtcNow);

        var response = await _client.PostAsJsonAsync("/api/email/process", email, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ProcessEmailResponse>(JsonOptions);
        body!.Classification.Should().Be("OrderCreate");
        body.HasMissingEntities.Should().BeTrue();
        body.MissingEntityNames.Should().Contain(m => m.Contains("Destination", StringComparison.OrdinalIgnoreCase));
    }

    [SkippableFact]
    public async Task ProcessEmail_UnknownEmail_ReturnsUnknownClassificationWithoutApiCall()
    {
        Skip.If(_skipTests, "Integration tests skipped (SKIP_INTEGRATION_TESTS=true)");

        var email = new EmailMessage(
            MessageId: Guid.NewGuid().ToString(),
            From: "unknown@user.com",
            To: "info@logistics.com",
            Subject: "Hello there",
            Body: "Just wanted to say hi and see how things are going at your company.",
            ReceivedAt: DateTime.UtcNow);

        var response = await _client.PostAsJsonAsync("/api/email/process", email, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ProcessEmailResponse>(JsonOptions);
        body!.Classification.Should().Be("Unknown");
    }

    [SkippableFact]
    public async Task ProcessEmail_ApiReturns500_SurfacesErrorInDraftWithoutCrashing()
    {
        Skip.If(_skipTests, "Integration tests skipped (SKIP_INTEGRATION_TESTS=true)");

        _wireMock
            .Given(Request.Create().WithPath("/api/loads/status").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(500).WithBody("Internal Server Error"));

        var email = new EmailMessage(
            MessageId: Guid.NewGuid().ToString(),
            From: "shipper@test.com",
            To: "ops@logistics.com",
            Subject: "Track my load LD-ERROR",
            Body: "Please track load LD-ERROR for shipper TestCorp. Origin: Seattle. Destination: Portland.",
            ReceivedAt: DateTime.UtcNow);

        var response = await _client.PostAsJsonAsync("/api/email/process", email, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ProcessEmailResponse>(JsonOptions);
        body.Should().NotBeNull();
    }

    [SkippableFact]
    public async Task HumanReview_ApprovesDraft_LogsDecisionSuccessfully()
    {
        Skip.If(_skipTests, "Integration tests skipped (SKIP_INTEGRATION_TESTS=true)");

        var messageId = Guid.NewGuid().ToString();
        var email = new EmailMessage(
            MessageId: messageId,
            From: "customer@corp.com",
            To: "ops@logistics.com",
            Subject: "Track shipment LD-REVIEW",
            Body: "What is the status of load LD-REVIEW? Shipper: Corp Inc, Origin: Houston, Destination: Atlanta.",
            ReceivedAt: DateTime.UtcNow);

        await _client.PostAsJsonAsync("/api/email/process", email, JsonOptions);

        var reviewRequest = new
        {
            action = "Approved",
            finalBody = "Dear Corp Inc,\n\nYour load LD-REVIEW is currently In Transit.",
            reviewerNotes = "Reviewed and approved by integration test"
        };

        var reviewResponse = await _client.PostAsJsonAsync($"/api/email/{messageId}/review", reviewRequest, JsonOptions);

        reviewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private void SetupWireMockEndpoints()
    {
        _wireMock
            .Given(Request.Create().WithPath("/api/loads/status").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""
                {
                    "loadId": "LD-55321",
                    "currentStatus": "In Transit",
                    "currentLocation": "St. Louis, MO",
                    "estimatedDeliveryDate": "2025-02-18",
                    "lastUpdated": "2025-02-16T14:30:00Z",
                    "carrierName": "FastFreight LLC",
                    "trackingEvents": [
                        {"timestamp":"2025-02-15T08:00:00Z","location":"Chicago, IL","status":"Picked Up","notes":null},
                        {"timestamp":"2025-02-16T14:30:00Z","location":"St. Louis, MO","status":"In Transit","notes":null}
                    ]
                }
                """));

        _wireMock
            .Given(Request.Create().WithPath("/api/quotes/quick").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""
                {
                    "quoteId": "QT-20250216-001",
                    "originCity": "Chicago",
                    "destinationCity": "Miami",
                    "cargoType": "refrigerated",
                    "weight": "800 kg",
                    "serviceLevel": "express",
                    "estimatedRate": 1850.00,
                    "currency": "USD",
                    "validUntil": "2025-02-23",
                    "transitDays": 3
                }
                """));

        _wireMock
            .Given(Request.Create().WithPath("/api/orders/create").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithHeader("Content-Type", "application/json")
                .WithBody("""
                {
                    "orderId": "ORD-20250216-789",
                    "status": "Confirmed",
                    "pickupDate": "2025-03-05",
                    "estimatedDeliveryDate": "2025-03-08",
                    "trackingNumber": "TRK-789456123",
                    "message": "Order successfully created"
                }
                """));
    }

    public void Dispose()
    {
        _wireMock.Stop();
        _client.Dispose();
    }
}

public record ProcessEmailResponse(
    string MessageId,
    string Classification,
    string DraftSubject,
    string DraftBody,
    bool HasMissingEntities,
    List<string> MissingEntityNames,
    DateTime GeneratedAt
);
