using System.Net.Http;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shark.Platform.Application;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Domain.Integration;
using Shark.Platform.Infrastructure;
using Shark.SharedKernel.Abstractions;
using Shark.SharedKernel.Clock;

// Delivers outbox events at-least-once. Consumers deduplicate by eventId (docs 4.4).
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddPlatformApplication();
builder.Services.AddPlatformInfrastructure(builder.Configuration);
builder.Services.AddHttpClient();

var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("OutboxDispatcher");

using (var controlScope = host.Services.CreateScope())
{
    var control = controlScope.ServiceProvider.GetRequiredService<IControlDatabase>();
    var tenants = await control.ListActiveConnectionsAsync();
    var total = 0;
    foreach (var tenant in tenants)
    {
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantConnectionHolder>().Bind(tenant);
        var worker = new OutboxDeliveryWorker(scope.ServiceProvider, logger);
        total += await worker.DeliverAsync(tenant.TenantCode);
    }

    logger.LogInformation("Outbox dispatch pass finished: {Tenants} tenants, {Delivered} events delivered.",
        tenants.Count, total);
}

return 0;

internal sealed class OutboxDeliveryWorker
{
    private static readonly TimeSpan[] Backoff =
    {
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10)
    };

    private readonly IRepository<OutboxEvent> _events;
    private readonly IRepository<IntegrationEndpoint> _endpoints;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ISystemClock _clock;
    private readonly ILogger _logger;

    public OutboxDeliveryWorker(IServiceProvider services, ILogger logger)
    {
        _events = services.GetRequiredService<IRepository<OutboxEvent>>();
        _endpoints = services.GetRequiredService<IRepository<IntegrationEndpoint>>();
        _httpFactory = services.GetRequiredService<IHttpClientFactory>();
        _clock = services.GetRequiredService<ISystemClock>();
        _logger = logger;
    }

    public async Task<int> DeliverAsync(string tenantCode)
    {
        var now = _clock.UtcNow;
        var pending = await _events.ListAsync(
            e => e.Status == "Pending" && e.NextRetryAt != null && e.NextRetryAt <= now, default);
        var delivered = 0;

        foreach (var evt in pending)
        {
            var endpoint = await _endpoints.FirstOrDefaultAsync(
                e => e.SystemCode == "OMS" && e.Status == "Active", default);
            if (endpoint is null)
            {
                await MarkFailureAsync(evt, "No active OMS integration endpoint configured.");
                continue;
            }

            try
            {
                var client = _httpFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(10);
                using var content = new StringContent(evt.Payload, Encoding.UTF8, "application/json");
                var response = await client.PostAsync(endpoint.BaseUrl.TrimEnd('/') + "/events", content);
                if (response.IsSuccessStatusCode)
                {
                    evt.Status = "Sent";
                    evt.LastError = null;
                    await _events.UpdateAsync(evt);
                    delivered++;
                }
                else
                {
                    await MarkFailureAsync(evt, $"HTTP {(int)response.StatusCode}");
                }
            }
            catch (Exception ex)
            {
                await MarkFailureAsync(evt, ex.Message);
            }
        }

        _logger.LogInformation("[{Tenant}] outbox: {Count} due, {Delivered} delivered.",
            tenantCode, pending.Count, delivered);
        return delivered;
    }

    private async Task MarkFailureAsync(OutboxEvent evt, string error)
    {
        evt.RetryCount += 1;
        evt.LastError = error;
        if (evt.RetryCount >= Backoff.Length)
        {
            evt.Status = "DeadLetter";
            evt.NextRetryAt = null;
            _logger.LogError("Event {EventId} moved to dead letter after {Retries} retries: {Error}",
                evt.EventId, evt.RetryCount, error);
        }
        else
        {
            evt.NextRetryAt = _clock.UtcNow.Add(Backoff[evt.RetryCount - 1]);
            _logger.LogWarning("Event {EventId} retry {Retry} scheduled: {Error}",
                evt.EventId, evt.RetryCount, error);
        }

        await _events.UpdateAsync(evt);
    }
}
