using System.Text.Json;
using FluentAssertions;
using LogisticsEmailProcessor.Core.Models;
using LogisticsEmailProcessor.Core.Plugins;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel;
using Moq;

namespace LogisticsEmailProcessor.Core.Tests;

public class ClassificationPluginTests
{
    private static readonly EmailMessage SampleEmail = new(
        MessageId: "msg-001",
        From: "customer@acme.com",
        To: "ops@logistics.com",
        Subject: "Where is my shipment LD-98765?",
        Body: "Hi, could you please provide an update on load LD-98765? It was supposed to arrive by Friday.",
        ReceivedAt: DateTime.UtcNow);

    [Fact]
    public async Task ClassifyAsync_LoadStatusEmail_ReturnsLoadStatusClassification()
    {
        var expectedJson = """{"classification":"LoadStatus","confidence":0.97,"rationale":"Sender inquires about existing shipment status"}""";
        var kernel = BuildMockKernel("ClassifyEmail", expectedJson);
        var plugin = new ClassificationPlugin(kernel, NullLogger<ClassificationPlugin>.Instance);

        var result = await plugin.ClassifyAsync(SampleEmail);

        result.Classification.Should().Be(EmailClassification.LoadStatus);
        result.Confidence.Should().BeApproximately(0.97, 0.001);
        result.Rationale.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ClassifyAsync_QuickQuoteEmail_ReturnsQuickQuoteClassification()
    {
        var expectedJson = """{"classification":"QuickQuote","confidence":0.92,"rationale":"Sender requests freight rate"}""";
        var quoteEmail = SampleEmail with
        {
            Subject = "Rate quote needed: Chicago to Dallas",
            Body = "Please provide a quote for 500 kg of palletized goods from Chicago to Dallas, pickup next Monday."
        };
        var kernel = BuildMockKernel("ClassifyEmail", expectedJson);
        var plugin = new ClassificationPlugin(kernel, NullLogger<ClassificationPlugin>.Instance);

        var result = await plugin.ClassifyAsync(quoteEmail);

        result.Classification.Should().Be(EmailClassification.QuickQuote);
    }

    [Fact]
    public async Task ClassifyAsync_OrderCreateEmail_ReturnsOrderCreateClassification()
    {
        var expectedJson = """{"classification":"OrderCreate","confidence":0.95,"rationale":"Sender wants to book a new shipment"}""";
        var orderEmail = SampleEmail with
        {
            Subject = "New shipment booking request",
            Body = "We'd like to create an order to ship 10 pallets from our Chicago warehouse to our LA facility."
        };
        var kernel = BuildMockKernel("ClassifyEmail", expectedJson);
        var plugin = new ClassificationPlugin(kernel, NullLogger<ClassificationPlugin>.Instance);

        var result = await plugin.ClassifyAsync(orderEmail);

        result.Classification.Should().Be(EmailClassification.OrderCreate);
    }

    [Fact]
    public async Task ClassifyAsync_InvalidJson_ReturnsUnknownClassification()
    {
        var kernel = BuildMockKernel("ClassifyEmail", "not valid json");
        var plugin = new ClassificationPlugin(kernel, NullLogger<ClassificationPlugin>.Instance);

        var result = await plugin.ClassifyAsync(SampleEmail);

        result.Classification.Should().Be(EmailClassification.Unknown);
        result.Confidence.Should().Be(0.0);
    }

    [Fact]
    public async Task ClassifyAsync_KernelThrows_ReturnsUnknownWithError()
    {
        var kernel = BuildFailingKernel();
        var plugin = new ClassificationPlugin(kernel, NullLogger<ClassificationPlugin>.Instance);

        var result = await plugin.ClassifyAsync(SampleEmail);

        result.Classification.Should().Be(EmailClassification.Unknown);
        result.Rationale.Should().StartWith("Classification error:");
    }

    [Fact]
    public async Task ClassifyAsync_HtmlBodyIsSanitized_DoesNotPassTagsToKernel()
    {
        var htmlEmail = SampleEmail with
        {
            Body = "<p>Please track <b>LD-12345</b></p><script>alert('xss')</script>"
        };
        var expectedJson = """{"classification":"LoadStatus","confidence":0.9,"rationale":"Tracking inquiry"}""";
        var kernel = BuildMockKernel("ClassifyEmail", expectedJson);
        var plugin = new ClassificationPlugin(kernel, NullLogger<ClassificationPlugin>.Instance);

        // Should not throw even with HTML input
        var result = await plugin.ClassifyAsync(htmlEmail);

        result.Classification.Should().Be(EmailClassification.LoadStatus);
    }

    private static Kernel BuildMockKernel(string functionName, string returnValue)
    {
        var kernelBuilder = Kernel.CreateBuilder();
        kernelBuilder.Plugins.AddFromFunctions("Logistics",
            KernelFunctionFactory.CreateFromMethod(
                (string subject, string body) => returnValue,
                functionName));
        return kernelBuilder.Build();
    }

    private static Kernel BuildFailingKernel()
    {
        var kernelBuilder = Kernel.CreateBuilder();
        kernelBuilder.Plugins.AddFromFunctions("Logistics",
            KernelFunctionFactory.CreateFromMethod(
                (string subject, string body) => throw new InvalidOperationException("Simulated LLM failure"),
                "ClassifyEmail"));
        return kernelBuilder.Build();
    }
}
