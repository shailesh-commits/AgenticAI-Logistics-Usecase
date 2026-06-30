using FluentAssertions;
using LogisticsEmailProcessor.Core.Plugins;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.SemanticKernel;

namespace LogisticsEmailProcessor.Core.Tests;

public class EntityExtractionPluginTests
{
    private const string LoadStatusBody = "Please check load LD-98765 for shipper Acme Corp, shipped from Chicago to Dallas.";
    private const string QuickQuoteBody = "Need a quote for 500 kg of palletized goods from Houston to Miami, pickup 2025-02-15, standard service.";
    private const string OrderCreateBody = "Create order: Shipper: Acme Corp, Consignee: Beta LLC, From: 123 Main St Chicago IL, To: 456 Oak Ave Dallas TX, 200 kg industrial parts, pickup 2025-02-20.";

    [Fact]
    public async Task ExtractLoadStatusAsync_FullEntity_ParsesAllFields()
    {
        var json = """{"loadId":"LD-98765","shipperName":"Acme Corp","originCity":"Chicago","destinationCity":"Dallas","expectedDeliveryDate":null}""";
        var kernel = BuildKernelWithResponse("ExtractLoadStatus", json);
        var plugin = new EntityExtractionPlugin(kernel, NullLogger<EntityExtractionPlugin>.Instance);

        var result = await plugin.ExtractLoadStatusAsync(LoadStatusBody);

        result.LoadId.Should().Be("LD-98765");
        result.ShipperName.Should().Be("Acme Corp");
        result.OriginCity.Should().Be("Chicago");
        result.DestinationCity.Should().Be("Dallas");
        result.ExpectedDeliveryDate.Should().BeNull();
    }

    [Fact]
    public async Task ExtractLoadStatusAsync_EmptyJson_ReturnsNullFields()
    {
        var kernel = BuildKernelWithResponse("ExtractLoadStatus", "{}");
        var plugin = new EntityExtractionPlugin(kernel, NullLogger<EntityExtractionPlugin>.Instance);

        var result = await plugin.ExtractLoadStatusAsync(LoadStatusBody);

        result.LoadId.Should().BeNull();
        result.ShipperName.Should().BeNull();
        result.OriginCity.Should().BeNull();
    }

    [Fact]
    public async Task ExtractQuickQuoteAsync_FullEntity_ParsesAllFields()
    {
        var json = """{"originCity":"Houston","destinationCity":"Miami","cargoType":"palletized","weight":"500 kg","pickupDate":"2025-02-15","serviceLevel":"standard"}""";
        var kernel = BuildKernelWithResponse("ExtractQuickQuote", json);
        var plugin = new EntityExtractionPlugin(kernel, NullLogger<EntityExtractionPlugin>.Instance);

        var result = await plugin.ExtractQuickQuoteAsync(QuickQuoteBody);

        result.OriginCity.Should().Be("Houston");
        result.DestinationCity.Should().Be("Miami");
        result.CargoType.Should().Be("palletized");
        result.Weight.Should().Be("500 kg");
        result.PickupDate.Should().Be("2025-02-15");
        result.ServiceLevel.Should().Be("standard");
    }

    [Fact]
    public async Task ExtractOrderCreateAsync_FullEntity_ParsesAllFields()
    {
        var json = """{"shipperName":"Acme Corp","consigneeName":"Beta LLC","originAddress":"123 Main St Chicago IL","destinationAddress":"456 Oak Ave Dallas TX","cargoDescription":"industrial parts","weight":"200 kg","dimensions":null,"pickupDate":"2025-02-20","specialInstructions":null}""";
        var kernel = BuildKernelWithResponse("ExtractOrderCreate", json);
        var plugin = new EntityExtractionPlugin(kernel, NullLogger<EntityExtractionPlugin>.Instance);

        var result = await plugin.ExtractOrderCreateAsync(OrderCreateBody);

        result.ShipperName.Should().Be("Acme Corp");
        result.ConsigneeName.Should().Be("Beta LLC");
        result.OriginAddress.Should().Be("123 Main St Chicago IL");
        result.DestinationAddress.Should().Be("456 Oak Ave Dallas TX");
        result.CargoDescription.Should().Be("industrial parts");
        result.Weight.Should().Be("200 kg");
        result.Dimensions.Should().BeNull();
        result.PickupDate.Should().Be("2025-02-20");
        result.SpecialInstructions.Should().BeNull();
    }

    [Fact]
    public async Task ExtractLoadStatusAsync_MalformedJson_ReturnsFallbackNullEntity()
    {
        var kernel = BuildKernelWithResponse("ExtractLoadStatus", "this is not json");
        var plugin = new EntityExtractionPlugin(kernel, NullLogger<EntityExtractionPlugin>.Instance);

        var result = await plugin.ExtractLoadStatusAsync(LoadStatusBody);

        result.Should().NotBeNull();
        result.LoadId.Should().BeNull();
        result.ShipperName.Should().BeNull();
    }

    [Fact]
    public async Task ExtractLoadStatusAsync_KernelThrowsTwice_ReturnsFallbackNullEntity()
    {
        var kernel = BuildFailingKernel("ExtractLoadStatus");
        var plugin = new EntityExtractionPlugin(kernel, NullLogger<EntityExtractionPlugin>.Instance);

        var result = await plugin.ExtractLoadStatusAsync(LoadStatusBody);

        result.Should().NotBeNull();
        result.LoadId.Should().BeNull();
    }

    private static Kernel BuildKernelWithResponse(string functionName, string response)
    {
        var kernelBuilder = Kernel.CreateBuilder();
        kernelBuilder.Plugins.AddFromFunctions("Logistics",
            KernelFunctionFactory.CreateFromMethod(
                (string body) => response,
                functionName));
        return kernelBuilder.Build();
    }

    private static Kernel BuildFailingKernel(string functionName)
    {
        var kernelBuilder = Kernel.CreateBuilder();
        kernelBuilder.Plugins.AddFromFunctions("Logistics",
            KernelFunctionFactory.CreateFromMethod(
                (string body) => throw new InvalidOperationException("Simulated kernel failure"),
                functionName));
        return kernelBuilder.Build();
    }
}
