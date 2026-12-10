using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shark.Platform.Application.Abstractions;
using Shark.Platform.Infrastructure.Migration;
using Shark.Testing.Fakes;
using Testcontainers.MsSql;
using Xunit;

namespace Shark.IntegrationTests.Infrastructure;

/// <summary>
/// Container-backed smoke test for the versioned migration runner. Opt-in because CI agents
/// do not necessarily have Docker: set SHARK_DOCKER_TESTS=1 to enable.
/// </summary>
public sealed class DockerFactAttribute : FactAttribute
{
    public DockerFactAttribute()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("SHARK_DOCKER_TESTS"), "1",
                StringComparison.Ordinal))
        {
            Skip = "Docker migration smoke test is opt-in (SHARK_DOCKER_TESTS=1).";
        }
    }
}

public static class RepoPath
{
    public static string DbRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 10 && current is not null; i++, current = current.Parent)
        {
            var candidate = Path.Combine(current.FullName, "db");
            if (Directory.Exists(Path.Combine(candidate, "control")) &&
                Directory.Exists(Path.Combine(candidate, "tenant")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("Cannot locate the db/ directory from the test output.");
    }
}

public class MigrationSmokeTests
{
    [DockerFact]
    public async Task ControlAndTenantScriptsApplyExactlyOnce()
    {
        await using var container = new MsSqlBuilder()
            .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
            .Build();
        await container.StartAsync();

        var connectionString = container.GetConnectionString();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Control"] = connectionString
            }).Build();
        var runner = new SqlScriptMigrationRunner(new EmptyControlDatabase(), configuration,
            NullLogger<SqlScriptMigrationRunner>.Instance);
        var root = RepoPath.DbRoot();

        var controlFirst = await runner.RunControlAsync(root);
        var controlSecond = await runner.RunControlAsync(root);
        Assert.Single(controlFirst.Applied);
        Assert.Empty(controlSecond.Applied);
        Assert.Equal(controlFirst.Applied, controlSecond.Skipped);
        Assert.Equal(controlFirst.Applied,
            await runner.GetAppliedScriptsAsync(connectionString, control: true));

        var tenantBuilder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = "Tenant_3PL001"
        };
        var tenant = new TenantConnection(1, "3PL001", "SqlServer",
            tenantBuilder.ConnectionString, "Tenant_3PL001");

        var tenantFirst = await runner.RunTenantAsync(tenant, root);
        var tenantSecond = await runner.RunTenantAsync(tenant, root);
        Assert.Equal(7, tenantFirst.Applied.Count);
        Assert.Empty(tenantSecond.Applied);
        Assert.Equal(tenantFirst.Applied.Count, tenantSecond.Skipped.Count);

        // Seed data is idempotent and the journal records checksums.
        await using var connection = new SqlConnection(tenantBuilder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM [dbo].[sys_permission] WHERE [permission_code] = 'wms.inbound.receive'",
            connection);
        Assert.Equal(1, Convert.ToInt32(await command.ExecuteScalarAsync()));
    }
}
