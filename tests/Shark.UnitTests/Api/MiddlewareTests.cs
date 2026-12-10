using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shark.Platform.Api.Middleware;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Contracts;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Tenancy;
using Shark.Testing.Fakes;
using Xunit;

namespace Shark.UnitTests.Api;

internal static class HttpTest
{
    public static DefaultHttpContext Context(string method, string path, string body = "")
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Response.Body = new MemoryStream();
        return context;
    }

    public static string ResponseText(this HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8, leaveOpen: true);
        return reader.ReadToEnd();
    }
}

public class RejectTenantInBodyMiddlewareTests
{
    private static RejectTenantInBodyMiddleware Sut(out Func<bool> called)
    {
        var flag = false;
        called = () => flag;
        return new RejectTenantInBodyMiddleware(_ => { flag = true; return Task.CompletedTask; });
    }

    [Theory]
    [InlineData("tenantId")]
    [InlineData("tenantCode")]
    [InlineData("tenant_id")]
    [InlineData("tenant_code")]
    [InlineData("TenantCode")]
    public async Task BusinessWrite_RejectsAnyTenantFieldInBody(string field)
    {
        var sut = Sut(out var called);
        var context = HttpTest.Context("POST", ApiRoutes.OutboundOrders, $"{{\"{field}\":\"OTHER\"}}");

        var ex = await Assert.ThrowsAsync<AppException>(() => sut.InvokeAsync(context));

        Assert.Equal(ErrorCodes.TenantInBodyForbidden, ex.Code);
        Assert.Equal(403, ex.HttpStatus);
        Assert.False(called());
    }

    [Fact]
    public async Task BusinessWrite_WithoutTenantFieldPassesAndBodyStaysReadable()
    {
        var sut = Sut(out var called);
        var context = HttpTest.Context("POST", ApiRoutes.Asns, "{\"externalNo\":\"A1\"}");

        await sut.InvokeAsync(context);

        Assert.True(called());
        Assert.Equal(0, context.Request.Body.Position); // rewound for model binding
        context.Request.Body.Position = 0;
        using var reader = new StreamReader(context.Request.Body, leaveOpen: true);
        Assert.Contains("A1", await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task LoginEndpoint_IsTheOnlyWriteAllowedToCarryTenantCode()
    {
        var sut = Sut(out var called);
        var context = HttpTest.Context("POST", ApiRoutes.Login, "{\"tenantCode\":\"3PL001\"}");
        await sut.InvokeAsync(context);
        Assert.True(called());
    }

    [Fact]
    public async Task GetRequestsAndNonJsonBodiesAreIgnored()
    {
        var sut = Sut(out var called);
        await sut.InvokeAsync(HttpTest.Context("GET", ApiRoutes.OutboundOrders, "{\"tenantCode\":\"X\"}"));

        var nonJson = HttpTest.Context("POST", ApiRoutes.Asns, "not-json");
        nonJson.Request.ContentType = "text/plain";
        await sut.InvokeAsync(nonJson);

        Assert.True(called());
    }
}

public class IdempotencyMiddlewareTests
{
    private static IdempotencyMiddleware Sut(out Func<bool> called)
    {
        var flag = false;
        called = () => flag;
        return new IdempotencyMiddleware(_ => { flag = true; return Task.CompletedTask; });
    }

    [Fact]
    public async Task WriteEndpoint_RequiresIdempotencyKey()
    {
        var sut = Sut(out var called);
        var context = HttpTest.Context("POST", ApiRoutes.OutboundOrders, "{}");

        var ex = await Assert.ThrowsAsync<AppException>(() => sut.InvokeAsync(context));
        Assert.Equal(ErrorCodes.InvalidRequest, ex.Code);
        Assert.False(called());
    }

    [Fact]
    public async Task WriteEndpoint_StoresTrimmedKey()
    {
        var sut = Sut(out var called);
        var context = HttpTest.Context("POST", ApiRoutes.Asns, "{}");
        context.Request.Headers[ContractHeaders.IdempotencyKey] = "  key-001  ";

        await sut.InvokeAsync(context);

        Assert.True(called());
        Assert.Equal("key-001", context.Items[IdempotencyMiddleware.ItemKey]);
    }

    [Fact]
    public async Task KeyLongerThan128CharactersIsRejected()
    {
        var sut = Sut(out _);
        var context = HttpTest.Context("PUT", ApiRoutes.OutboundOrderByNo, "{}");
        context.Request.Headers[ContractHeaders.IdempotencyKey] = new string('x', 129);
        await Assert.ThrowsAsync<AppException>(() => sut.InvokeAsync(context));
    }

    [Fact]
    public async Task ReadEndpointsAndLoginAreExempt()
    {
        var sut = Sut(out var called);
        await sut.InvokeAsync(HttpTest.Context("GET", ApiRoutes.InventorySnapshots));
        await sut.InvokeAsync(HttpTest.Context("POST", ApiRoutes.Login, "{}"));
        Assert.True(called());
    }
}

public class TraceIdMiddlewareTests
{
    [Fact]
    public async Task EchoesIncomingRequestIdAndContractVersion()
    {
        var tenant = new FakeTenantContext();
        var context = HttpTest.Context("GET", ApiRoutes.InventorySnapshots);
        context.Request.Headers[ContractHeaders.RequestId] = "caller-trace-42";
        var sut = new TraceIdMiddleware(_ => Task.CompletedTask);

        await sut.InvokeAsync(context, tenant, NullLogger<TraceIdMiddleware>.Instance);

        Assert.Equal("caller-trace-42", context.Response.Headers[ContractHeaders.RequestId].ToString());
        Assert.Equal(ContractHeaders.ContractVersionValue,
            context.Response.Headers[ContractHeaders.ContractVersion].ToString());
        Assert.Equal("caller-trace-42", tenant.TraceId);
        Assert.Equal("caller-trace-42", context.Items["traceId"]);
    }

    [Fact]
    public async Task GeneratesAndTruncatesWhenMissingOrTooLong()
    {
        var tenant = new FakeTenantContext();
        var sut = new TraceIdMiddleware(_ => Task.CompletedTask);

        var missing = HttpTest.Context("GET", "/health");
        await sut.InvokeAsync(missing, tenant, NullLogger<TraceIdMiddleware>.Instance);
        Assert.Equal(32, tenant.TraceId.Length);

        var longOne = HttpTest.Context("GET", "/health");
        longOne.Request.Headers[ContractHeaders.RequestId] = new string('a', 200);
        await sut.InvokeAsync(longOne, tenant, NullLogger<TraceIdMiddleware>.Instance);
        Assert.Equal(64, tenant.TraceId.Length);
    }
}

public class GlobalExceptionMiddlewareTests
{
    [Fact]
    public async Task AppExceptionBecomesStandardEnvelopeWithStatusAndTraceId()
    {
        var tenant = new FakeTenantContext { TraceId = "trace-9" };
        var context = HttpTest.Context("POST", ApiRoutes.Asns);
        var sut = new GlobalExceptionMiddleware(
            _ => throw AppException.InsufficientStock("short of 3 EA"),
            NullLogger<GlobalExceptionMiddleware>.Instance);

        await sut.InvokeAsync(context, tenant);

        Assert.Equal(422, context.Response.StatusCode);
        using var document = JsonDocument.Parse(context.ResponseText());
        Assert.Equal(ErrorCodes.InsufficientStock, document.RootElement.GetProperty("code").GetString());
        Assert.Equal("trace-9", document.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task UnexpectedExceptionNeverLeaksStackTrace()
    {
        var context = HttpTest.Context("GET", "/health");
        var sut = new GlobalExceptionMiddleware(
            _ => throw new InvalidOperationException("secret connection string"),
            NullLogger<GlobalExceptionMiddleware>.Instance);

        await sut.InvokeAsync(context, new FakeTenantContext());

        Assert.Equal(500, context.Response.StatusCode);
        var json = context.ResponseText();
        Assert.Contains(ErrorCodes.Internal, json);
        Assert.DoesNotContain("secret connection string", json);
        Assert.DoesNotContain("StackTrace", json);
    }
}

public class TenantResolutionMiddlewareTests
{
    private sealed class Provider : ITenantDbProvider
    {
        public string? LastCode { get; private set; }

        public Task<TenantConnection?> ResolveAsync(string tenantCode, CancellationToken ct = default)
        {
            LastCode = tenantCode;
            return Task.FromResult<TenantConnection?>(new TenantConnection(
                9, tenantCode, "SqlServer", "Server=.;Database=Tenant_" + tenantCode, "Tenant_" + tenantCode));
        }

        public Task<TenantInfo?> GetTenantAsync(string tenantCode, CancellationToken ct = default) =>
            Task.FromResult<TenantInfo?>(new TenantInfo(9, tenantCode, "Demo", "Active", "v1"));
    }

    private sealed class Holder : ITenantConnectionHolder
    {
        public TenantConnection? Current { get; private set; }
        public void Bind(TenantConnection connection) => Current = connection;
        public void Clear() => Current = null;
    }

    private static IConfiguration Config() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ServiceClients:key-1"] = "3PL001"
        }).Build();

    private static TenantResolutionMiddleware Sut(out Func<bool> called)
    {
        var flag = false;
        called = () => flag;
        return new TenantResolutionMiddleware(_ => { flag = true; return Task.CompletedTask; });
    }

    [Fact]
    public async Task JwtClaimResolvesTenantAndBindsConnection()
    {
        var sut = Sut(out var called);
        var tenant = new FakeTenantContext { IsResolved = false };
        var holder = new Holder();
        var provider = new Provider();
        var context = HttpTest.Context("GET", ApiRoutes.OutboundOrderByNo);
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimNames.TenantCode, "3PL001"),
            new Claim("sub", "100"),
            new Claim(ClaimNames.OwnerScope, "21,22,21"),
            new Claim(ClaimNames.WarehouseScope, "11")
        }, "TestAuth"));

        await sut.InvokeAsync(context, tenant, holder, provider, Config(),
            NullLogger<TenantResolutionMiddleware>.Instance);

        Assert.Equal("3PL001", provider.LastCode);
        Assert.Equal("3PL001", tenant.TenantCode);
        Assert.Equal(9, tenant.TenantDatabaseId);
        Assert.Equal(new long[] { 21, 22 }, tenant.AllowedOwnerIds);
        Assert.Equal(new long[] { 11 }, tenant.AllowedWarehouseIds);
        Assert.Equal("Tenant_3PL001", holder.Current?.DatabaseName);
        Assert.True(called());
    }

    [Fact]
    public async Task PlatformAdminTokenIsRefusedOnTenantBusinessEndpoints()
    {
        var sut = Sut(out _);
        var context = HttpTest.Context("GET", ApiRoutes.InventoryQuery);
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimNames.TenantCode, "PLATFORM")
        }, "TestAuth"));

        var ex = await Assert.ThrowsAsync<AppException>(() => sut.InvokeAsync(context,
            new FakeTenantContext(), new Holder(), new Provider(), Config(),
            NullLogger<TenantResolutionMiddleware>.Instance));
        Assert.Equal(ErrorCodes.Forbidden, ex.Code);
    }

    [Fact]
    public async Task ApiKeyHeaderTenantMustMatchItsBinding()
    {
        var sut = Sut(out _);
        var context = HttpTest.Context("POST", ApiRoutes.OutboundOrders, "{}");
        context.Request.Headers[ContractHeaders.ApiKey] = "key-1";
        context.Request.Headers[ContractHeaders.TenantCode] = "3PL999";

        var ex = await Assert.ThrowsAsync<AppException>(() => sut.InvokeAsync(context,
            new FakeTenantContext(), new Holder(), new Provider(), Config(),
            NullLogger<TenantResolutionMiddleware>.Instance));
        Assert.Equal(ErrorCodes.Forbidden, ex.Code);
    }

    [Fact]
    public async Task LoginReadsTenantCodeFromBodyBeforeJwtExists()
    {
        var sut = Sut(out var called);
        var provider = new Provider();
        var context = HttpTest.Context("POST", ApiRoutes.Login, "{\"tenantCode\":\"3PL001\"}");

        await sut.InvokeAsync(context, new FakeTenantContext(), new Holder(), provider, Config(),
            NullLogger<TenantResolutionMiddleware>.Instance);

        Assert.Equal("3PL001", provider.LastCode);
        Assert.Equal(0, context.Request.Body.Position);
        Assert.True(called());
    }

    [Fact]
    public async Task InfrastructurePathsSkipTenantResolution()
    {
        var sut = Sut(out var called);
        var provider = new Provider();
        await sut.InvokeAsync(HttpTest.Context("GET", "/health/live"), new FakeTenantContext(),
            new Holder(), provider, Config(), NullLogger<TenantResolutionMiddleware>.Instance);

        Assert.Null(provider.LastCode);
        Assert.True(called());
    }

    [Fact]
    public async Task MissingTenantIdentityReturnsStableError()
    {
        var sut = Sut(out _);
        var ex = await Assert.ThrowsAsync<AppException>(() => sut.InvokeAsync(
            HttpTest.Context("GET", ApiRoutes.InventorySnapshots), new FakeTenantContext(),
            new Holder(), new Provider(), Config(), NullLogger<TenantResolutionMiddleware>.Instance));
        Assert.Equal(ErrorCodes.TenantNotResolved, ex.Code);
        Assert.Equal(400, ex.HttpStatus);
    }
}
