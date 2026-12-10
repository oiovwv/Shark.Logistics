using Serilog;
using Shark.Host.Extensions;
using Shark.Platform.Api.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, configuration) =>
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .WriteTo.Console());

builder.Services.AddSharkHost(builder.Configuration);

var app = builder.Build();

app.UseSerilogRequestLogging();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// GlobalException -> TraceId -> tenant-body guard -> Authentication -> tenant resolution
// -> rate limiting -> Idempotency-Key -> Authorization.
app.UseSharkPipeline();

app.MapHealthChecks("/health");
app.MapControllers();

app.Run();
