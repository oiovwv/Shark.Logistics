using Shark.Platform.Application.Abstractions;
using Shark.Platform.Application.Services;
using Shark.Platform.Domain.Integration;
using Shark.Platform.Domain.Tenant;
using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Outbox;
using Shark.Testing.Fakes;
using Xunit;

namespace Shark.UnitTests.Platform;

public sealed class IdempotencyServiceTests
{
    private sealed class Payload
    {
        public int Qty { get; set; }
    }

    private sealed class Result
    {
        public string OrderNo { get; set; } = string.Empty;
    }

    private static (IdempotencyService Service, InMemoryIdempotencyStore Store, FixedClock Clock) Build(
        string tenant = "3PL001")
    {
        var clock = new FixedClock();
        var store = new InMemoryIdempotencyStore(clock);
        var tenantContext = new FakeTenantContext { TenantCode = tenant };
        return (new IdempotencyService(store, tenantContext), store, clock);
    }

    [Fact]
    public async Task SameKeyAndSamePayload_ReplaysFirstResponseWithoutRerunningHandler()
    {
        var (service, _, _) = Build();
        var calls = 0;
        var request = new Payload { Qty = 5 };

        var first = await service.ExecuteAsync("POST:/api/v1/wms/outbound-orders", "key-1", request,
            () => { calls++; return Task.FromResult(new Result { OrderNo = "OB001" }); });
        var second = await service.ExecuteAsync("POST:/api/v1/wms/outbound-orders", "key-1", request,
            () => { calls++; return Task.FromResult(new Result { OrderNo = "OB002" }); });

        Assert.Equal(1, calls);
        Assert.Equal(first.OrderNo, second.OrderNo);
        Assert.Equal("OB001", second.OrderNo);
    }

    [Fact]
    public async Task SameKeyDifferentPayload_ReturnsDuplicateRequestConflict()
    {
        var (service, _, _) = Build();
        await service.ExecuteAsync("scope", "key-1", new Payload { Qty = 5 },
            () => Task.FromResult(new Result { OrderNo = "OB001" }));

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            service.ExecuteAsync("scope", "key-1", new Payload { Qty = 6 },
                () => Task.FromResult(new Result { OrderNo = "OB002" })));

        Assert.Equal(ErrorCodes.DuplicateRequest, ex.Code);
        Assert.Equal(409, ex.HttpStatus);
    }

    [Fact]
    public async Task FailedHandler_ReleasesKeySoTheCallerCanRetry()
    {
        var (service, store, _) = Build();
        var request = new Payload { Qty = 5 };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ExecuteAsync("scope", "key-1", request,
                () => Task.FromException<Result>(new InvalidOperationException("db down"))));

        Assert.Null(await store.GetAsync("3PL001:scope", "key-1"));

        var retried = await service.ExecuteAsync("scope", "key-1", request,
            () => Task.FromResult(new Result { OrderNo = "OB003" }));
        Assert.Equal("OB003", retried.OrderNo);
    }

    [Fact]
    public async Task ScopeIsTenantIsolated()
    {
        var (serviceA, _, _) = Build("3PL001");
        var (serviceB, _, _) = Build("3PL002");
        var request = new Payload { Qty = 1 };

        var a = await serviceA.ExecuteAsync("scope", "same-key", request,
            () => Task.FromResult(new Result { OrderNo = "A" }));
        var b = await serviceB.ExecuteAsync("scope", "same-key", request,
            () => Task.FromResult(new Result { OrderNo = "B" }));

        Assert.Equal("A", a.OrderNo);
        Assert.Equal("B", b.OrderNo);
    }

    [Fact]
    public async Task EmptyKeyIsRejected()
    {
        var (service, _, _) = Build();
        await Assert.ThrowsAsync<AppException>(() =>
            service.ExecuteAsync("scope", " ", new Payload { Qty = 1 },
                () => Task.FromResult(new Result())));
    }
}

public sealed class PermissionServiceTests
{
    private static PermissionService Build(FakeTenantContext tenant,
        InMemoryRepository<SysUserRole>? userRoles = null,
        InMemoryRepository<SysRolePermission>? rolePermissions = null,
        InMemoryRepository<SysPermission>? permissions = null,
        InMemoryRepository<SysDataScope>? scopes = null) =>
        new(userRoles ?? new InMemoryRepository<SysUserRole>(),
            rolePermissions ?? new InMemoryRepository<SysRolePermission>(),
            permissions ?? new InMemoryRepository<SysPermission>(),
            scopes ?? new InMemoryRepository<SysDataScope>(), tenant);

    [Fact]
    public async Task PlatformAdminTokenHasNoTenantBusinessPermissions()
    {
        var service = Build(new FakeTenantContext { IsPlatformAdmin = true });
        Assert.False(await service.HasPermissionAsync("wms.inbound.receive"));
        await Assert.ThrowsAsync<AppException>(() =>
            service.EnsurePermissionAsync("wms.inbound.receive"));
    }

    [Fact]
    public async Task RoleChainGrantsPermission()
    {
        var userRoles = new InMemoryRepository<SysUserRole>();
        var rolePermissions = new InMemoryRepository<SysRolePermission>();
        var permissions = new InMemoryRepository<SysPermission>();
        await userRoles.InsertAsync(new SysUserRole { Id = 1, UserId = 100, RoleId = 7 });
        await rolePermissions.InsertAsync(new SysRolePermission { Id = 2, RoleId = 7, PermissionId = 9 });
        await permissions.InsertAsync(new SysPermission { Id = 9, PermissionCode = "wms.inbound.receive" });

        var service = Build(new FakeTenantContext { UserId = "100" },
            userRoles, rolePermissions, permissions);

        Assert.True(await service.HasPermissionAsync("wms.inbound.receive"));
        Assert.False(await service.HasPermissionAsync("wms.inventory.adjust"));
        await service.EnsurePermissionAsync("wms.inbound.receive");
    }

    [Fact]
    public async Task OwnerAndWarehouseScopesAreBothEnforced()
    {
        var tenant = new FakeTenantContext
        {
            UserId = "100",
            AllowedOwnerIds = new long[] { 21 },
            AllowedWarehouseIds = new long[] { 11 }
        };
        var service = Build(tenant);

        await service.EnsureOwnerAccessAsync(21);
        await service.EnsureWarehouseAccessAsync(11);

        var ownerEx = await Assert.ThrowsAsync<AppException>(() => service.EnsureOwnerAccessAsync(99));
        var whEx = await Assert.ThrowsAsync<AppException>(() => service.EnsureWarehouseAccessAsync(99));
        Assert.Equal(ErrorCodes.Forbidden, ownerEx.Code);
        Assert.Equal(ErrorCodes.Forbidden, whEx.Code);
    }

    [Fact]
    public async Task LoadScopes_AllScopeWinsAndValuesAreDistinct()
    {
        var scopes = new InMemoryRepository<SysDataScope>();
        await scopes.InsertAsync(new SysDataScope { Id = 1, UserId = 100, ScopeType = "Owner", ScopeValue = "21" });
        await scopes.InsertAsync(new SysDataScope { Id = 2, UserId = 100, ScopeType = "Owner", ScopeValue = "21" });
        await scopes.InsertAsync(new SysDataScope { Id = 3, UserId = 100, ScopeType = "Warehouse", ScopeValue = "11" });

        var partial = await Build(new FakeTenantContext(), scopes: scopes).LoadScopesAsync(100);
        Assert.False(partial.All);
        Assert.Single(partial.OwnerIds);
        Assert.Equal(new[] { "11" }, partial.WarehouseIds);

        await scopes.InsertAsync(new SysDataScope { Id = 4, UserId = 100, ScopeType = "All", ScopeValue = "" });
        var all = await Build(new FakeTenantContext(), scopes: scopes).LoadScopesAsync(100);
        Assert.True(all.All);
        Assert.Empty(all.OwnerIds);
    }
}

public sealed class OutboxServiceTests
{
    [Fact]
    public async Task WriteAsync_PersistsCanonicalEnvelopeWithTenantAndTraceId()
    {
        var events = new InMemoryRepository<OutboxEvent>();
        var tenant = new FakeTenantContext { TenantCode = "3PL001", TraceId = "trace-abc" };
        var clock = new FixedClock();
        var service = new OutboxService(events, tenant, clock);

        await service.WriteAsync("wms.outbound.accepted", "OUTBOUND_ORDER", "OB001",
            new { externalNo = "EXT-1" });

        var stored = Assert.Single(events.Rows);
        Assert.Equal("Pending", stored.Status);
        Assert.Equal(0, stored.RetryCount);
        Assert.Equal("trace-abc", stored.TraceId);
        Assert.Equal("OB001", stored.AggregateId);
        Assert.Equal("wms.outbound.accepted", stored.EventType);

        var envelope = IntegrationEventJson.Deserialize(stored.Payload)!;
        Assert.Equal(stored.EventId, envelope.EventId);
        Assert.Equal("1.0", envelope.EventVersion);
        Assert.Equal("3PL001", envelope.TenantCode);
        Assert.Equal("WMS", envelope.Source);
        Assert.Equal("trace-abc", envelope.TraceId);
        Assert.Equal(clock.UtcNow, envelope.OccurredAt);
    }

    [Fact]
    public async Task WriteAsync_DerivesSourceFromEventPrefix()
    {
        var events = new InMemoryRepository<OutboxEvent>();
        var service = new OutboxService(events, new FakeTenantContext(), new FixedClock());

        await service.WriteAsync("tms.shipment.dispatched", "SHIPMENT", "S1", new { });
        await service.WriteAsync("oms.order.created", "ORDER", "O1", new { });

        var rows = events.Rows;
        Assert.Equal("TMS", IntegrationEventJson.Deserialize(rows[0].Payload)!.Source);
        Assert.Equal("OMS", IntegrationEventJson.Deserialize(rows[1].Payload)!.Source);
    }
}
