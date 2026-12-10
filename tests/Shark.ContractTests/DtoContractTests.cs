using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Shark.SharedKernel.Outbox;
using Shark.SharedKernel.Results;
using Shark.Wms.Application.Contracts;
using Shark.Wms.Application.Events;
using Xunit;

namespace Shark.ContractTests;

public class DtoContractTests
{
    private static IReadOnlyCollection<ValidationResult> Validate(object dto)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(dto, new ValidationContext(dto), results, validateAllProperties: true);
        return results;
    }

    private static CreateOutboundOrderRequest ValidOrder() => new()
    {
        ExternalOrderNo = "SO202612090001",
        WarehouseCode = "WH01",
        OwnerCode = "OWNER_A",
        Lines = new[] { new OutboundLineRequest { LineNo = 1, SkuCode = "SKU1", Qty = 2m } }
    };

    [Fact]
    public void ValidOutboundOrderPassesDataAnnotations()
    {
        Assert.Empty(Validate(ValidOrder()));
    }

    [Theory]
    [InlineData("ExternalOrderNo")]
    [InlineData("WarehouseCode")]
    [InlineData("OwnerCode")]
    public void RequiredFieldsAreEnforced(string field)
    {
        var request = ValidOrder();
        typeof(CreateOutboundOrderRequest).GetProperty(field)!
            .SetValue(request, string.Empty);

        Assert.Contains(Validate(request), r => r.MemberNames.Contains(field));
    }

    [Fact]
    public void OutboundOrderRequiresAtLeastOneLineAndPositiveQuantity()
    {
        var empty = ValidOrder();
        typeof(CreateOutboundOrderRequest).GetProperty("Lines")!
            .SetValue(empty, Array.Empty<OutboundLineRequest>());
        Assert.NotEmpty(Validate(empty));

        // DataAnnotations does not recurse into nested objects, so validate the line itself.
        Assert.NotEmpty(Validate(new OutboundLineRequest
        {
            LineNo = 1, SkuCode = "SKU1", Qty = 0m
        }));
    }

    [Fact]
    public void AsnAndInventoryRequestsCarryTheRequiredFields()
    {
        var asn = new CreateAsnRequest
        {
            ExternalNo = "ASN1",
            WarehouseCode = "WH01",
            OwnerCode = "OWNER_A",
            Lines = new[] { new AsnLineRequest { LineNo = 1, SkuCode = "SKU1", Qty = 1m } }
        };
        Assert.Empty(Validate(asn));

        var inventory = new InventoryQueryRequest();
        Assert.Equal(2, Validate(inventory).Count);

        inventory = new InventoryQueryRequest { OwnerCode = "OWNER_A", WarehouseCode = "WH01" };
        Assert.Empty(Validate(inventory));
    }

    [Fact]
    public void ResponseEnvelopeAndPaginationUseTheDocumentedShape()
    {
        var json = JsonSerializer.Serialize(ApiResult.Ok(new { orderNo = "OB001" }, "trace-1"),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var envelope = JsonDocument.Parse(json);
        Assert.Equal(new[] { "code", "data", "message", "traceId" },
            envelope.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n));

        var pageJson = JsonSerializer.Serialize(new PagedResult<string> { Page = 1, PageSize = 20, Total = 3 },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var page = JsonDocument.Parse(pageJson);
        Assert.True(page.RootElement.TryGetProperty("page", out _));
        Assert.True(page.RootElement.TryGetProperty("pageSize", out _));
        Assert.True(page.RootElement.TryGetProperty("total", out _));
    }

    [Fact]
    public void ShippedEventUsesTheFrozenMinimalPayload()
    {
        var data = new ShippedData("SO1", "SH1", "SF", "TRACK1",
            new[] { new ShippedPackageData("PKG1", 1.2m, 0.3m) },
            new[] { new ShippedLineData(1, "SKU1", 2m) },
            new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));
        var envelope = WmsEventFactory.CreateShipped("3PL001", "trace-1",
            new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc), "SH1", data);

        var json = IntegrationEventJson.Serialize(envelope);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        foreach (var field in new[]
                 {
                     "eventId", "eventType", "eventVersion", "occurredAt", "tenantCode",
                     "source", "aggregateId", "traceId", "data"
                 })
        {
            Assert.True(root.TryGetProperty(field, out _), $"Missing envelope field {field}");
        }

        Assert.Equal("wms.outbound.shipped", root.GetProperty("eventType").GetString());
        Assert.Equal("1.0", root.GetProperty("eventVersion").GetString());
        Assert.Equal("3PL001", root.GetProperty("tenantCode").GetString());

        var payload = root.GetProperty("data");
        foreach (var field in new[]
                 {
                     "externalOrderNo", "shipmentNo", "carrierCode", "trackingNo",
                     "packages", "lines", "shippedAt"
                 })
        {
            Assert.True(payload.TryGetProperty(field, out _), $"Missing shipped payload field {field}");
        }

        Assert.Single(payload.GetProperty("packages").EnumerateArray());
        Assert.Single(payload.GetProperty("lines").EnumerateArray());
    }

    [Fact]
    public void InvalidEventJsonThrows()
    {
        Assert.Throws<JsonException>(() => IntegrationEventJson.Deserialize("not-json"));
    }
}
