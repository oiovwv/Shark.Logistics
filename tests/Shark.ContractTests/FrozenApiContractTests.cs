using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Shark.Platform.Api.Controllers;
using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Errors;
using Shark.Wms.Api.Controllers;
using Shark.Wms.Domain.Enums;
using Xunit;

namespace Shark.ContractTests;

public class FrozenApiContractTests
{
    private static IReadOnlyCollection<string> ControllerRoutes()
    {
        var routes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var assemblies = new[] { typeof(TenantsController).Assembly, typeof(OutboundOrdersController).Assembly };

        foreach (var type in assemblies.SelectMany(a => a.GetTypes())
                     .Where(t => typeof(ControllerBase).IsAssignableFrom(t)))
        {
            var prefix = type.GetCustomAttribute<RouteAttribute>()?.Template ?? string.Empty;
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance |
                                                  BindingFlags.DeclaredOnly))
            {
                foreach (var attribute in method.GetCustomAttributes<HttpMethodAttribute>())
                {
                    var segments = new[] { prefix.Trim('/'), (attribute.Template ?? string.Empty).Trim('/') }
                        .Where(s => s.Length > 0);
                    routes.Add("/" + string.Join("/", segments));
                }
            }
        }

        return routes;
    }

    [Fact]
    public void AllDeclaredRoutesAreVersioned()
    {
        var constants = typeof(ApiRoutes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(v => v.StartsWith("/api/", StringComparison.Ordinal))
            .ToArray();

        Assert.All(constants, route => Assert.StartsWith(ApiRoutes.Base, route));
        Assert.Equal(constants.Length, constants.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void EveryControllerRouteBelongsToTheFrozenContract()
    {
        var prefixes = typeof(ApiRoutes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!)
            .Where(v => v.StartsWith("/api/", StringComparison.Ordinal) && v != ApiRoutes.Base)
            .ToArray();

        foreach (var route in ControllerRoutes())
        {
            Assert.True(prefixes.Any(p => route.Equals(p, StringComparison.OrdinalIgnoreCase) ||
                                          route.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase)),
                $"Undeclared route in the v1 contract: {route}");
        }
    }

    [Theory]
    [InlineData(ApiRoutes.OutboundOrders)]
    [InlineData(ApiRoutes.OutboundOrderByNo)]
    [InlineData(ApiRoutes.OutboundCancel)]
    [InlineData(ApiRoutes.OutboundHold)]
    [InlineData(ApiRoutes.OutboundRelease)]
    [InlineData(ApiRoutes.OutboundAllocate)]
    [InlineData(ApiRoutes.Asns)]
    [InlineData(ApiRoutes.Receipts)]
    [InlineData(ApiRoutes.PutawayTasks)]
    [InlineData(ApiRoutes.Returns)]
    [InlineData(ApiRoutes.InventoryQuery)]
    [InlineData(ApiRoutes.InventorySnapshots)]
    [InlineData(ApiRoutes.InventoryReservations)]
    [InlineData(ApiRoutes.TenantProvision)]
    [InlineData(ApiRoutes.Login)]
    [InlineData(ApiRoutes.Refresh)]
    [InlineData(ApiRoutes.PlatformLogin)]
    public void Phase0AndPhase1EndpointsAreImplemented(string route)
    {
        Assert.Contains(route, ControllerRoutes());
    }

    [Fact]
    public void EventCatalogIsUniqueLowerDotNotationAndComplete()
    {
        Assert.Equal(EventCatalog.All.Count, EventCatalog.All.Distinct().Count());
        Assert.All(EventCatalog.All, name =>
        {
            Assert.Matches(@"^[a-z]+\.[a-z_]+\.[a-z_]+$", name);
            Assert.Contains(".", name);
        });
        Assert.Contains(EventCatalog.OutboundShipped, EventCatalog.All);
        Assert.Contains(EventCatalog.InboundReceived, EventCatalog.All);
        Assert.Contains(EventCatalog.PodUploaded, EventCatalog.All);
    }

    [Fact]
    public void ErrorCatalogMatchesStableCodesAndHttpStatuses()
    {
        var constants = typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .ToDictionary(f => (string)f.GetRawConstantValue()!, f => f.Name,
                StringComparer.Ordinal);

        var expected = new Dictionary<string, int>
        {
            [ErrorCodes.InvalidRequest] = 400,
            [ErrorCodes.Unauthorized] = 401,
            [ErrorCodes.Forbidden] = 403,
            [ErrorCodes.NotFound] = 404,
            [ErrorCodes.DuplicateRequest] = 409,
            [ErrorCodes.InvalidState] = 409,
            [ErrorCodes.InsufficientStock] = 422,
            [ErrorCodes.OrderLocked] = 423,
            [ErrorCodes.RateLimited] = 429,
            [ErrorCodes.Internal] = 500
        };

        Assert.Equal(expected.Count, ErrorCatalog.Map.Count);
        foreach (var (code, status) in expected)
        {
            Assert.True(ErrorCatalog.Map.TryGetValue(code, out var actual), $"Missing error code {code}");
            Assert.Equal(status, actual);
            Assert.True(constants.ContainsKey(code), $"{code} is not defined in ErrorCodes");
        }
    }

    [Fact]
    public void StatusMappingCoversEveryOutboundStatus()
    {
        foreach (var status in Enum.GetValues<OutboundStatus>())
        {
            var name = Enum.GetName(status)!;
            Assert.NotEmpty(StatusMapping.WmsToOms(name));
        }

        Assert.Equal("Shipped", StatusMapping.WmsToOms("Shipped"));
        Assert.Equal("Exception", StatusMapping.WmsToOms("OnHold"));
        Assert.Equal("Shipped", StatusMapping.TmsToOms("InTransit"));
        Assert.Equal("Dispatched", StatusMapping.ShippedToTms());
        Assert.Throws<KeyNotFoundException>(() => StatusMapping.WmsToOms("Unknown"));
    }

    [Fact]
    public void HeaderContractIsStable()
    {
        Assert.Equal("Idempotency-Key", ContractHeaders.IdempotencyKey);
        Assert.Equal("X-Request-Id", ContractHeaders.RequestId);
        Assert.Equal("X-Contract-Version", ContractHeaders.ContractVersion);
        Assert.Equal("1.0", ContractHeaders.ContractVersionValue);
        Assert.Equal("tenant_code", ClaimNames.TenantCode);
    }
}
