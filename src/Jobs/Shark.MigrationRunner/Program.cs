using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shark.Platform.Application;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Infrastructure;

// Usage: dotnet run --project src/Jobs/Shark.MigrationRunner -- --root ./db
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddPlatformApplication();
builder.Services.AddPlatformInfrastructure(builder.Configuration);

var host = builder.Build();
var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("MigrationRunner");
var root = GetArgument(args, "--root");

using var scope = host.Services.CreateScope();
var runner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
var reports = await runner.RunAllTenantsAsync(root);

var failed = false;
foreach (var report in reports)
{
    logger.LogInformation("[{Target}] applied {Applied} script(s), skipped {Skipped}",
        report.Target, report.Applied.Count, report.Skipped.Count);
    foreach (var script in report.Applied)
    {
        logger.LogInformation("  + {Script}", script);
    }

    foreach (var problem in report.Skipped.Where(s => s.StartsWith("FAILED", StringComparison.Ordinal)))
    {
        failed = true;
        logger.LogError("  ! {Problem}", problem);
    }
}

// Docs 1.3.4: every tenant schema version must be queryable; a failed tenant must not pass CI silently.
return failed ? 1 : 0;

static string? GetArgument(string[] args, string name)
{
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
        {
            return args[i + 1];
        }
    }

    return null;
}
