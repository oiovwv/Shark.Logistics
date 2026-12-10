using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shark.Platform.Application.Abstractions;

namespace Shark.Platform.Infrastructure.Migration;

/// <summary>
/// A04 / docs 1.3.4. DbUp-style versioned migrations without runtime CodeFirst:
/// - ordered, immutable .sql scripts in db/control and db/tenant;
/// - a journal table per database records script name + checksum + applied time;
/// - control database migrates once, every active tenant database migrates independently;
/// - scripts are idempotent (IF OBJECT_ID / IF NOT EXISTS), so a partial failure can be retried.
/// Swap this class for a DbUp-backed implementation later if the team prefers that library;
/// the IMigrationRunner port and the journal structure stay unchanged.
/// </summary>
public sealed class SqlScriptMigrationRunner : IMigrationRunner
{
    private const string ControlJournal = "plt_schema_migration";
    private const string TenantJournal = "schema_migration";

    private readonly IControlDatabase _control;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SqlScriptMigrationRunner> _logger;
    private readonly string _controlConnectionString;

    public SqlScriptMigrationRunner(IControlDatabase control, IConfiguration configuration,
        ILogger<SqlScriptMigrationRunner> logger)
    {
        _control = control;
        _configuration = configuration;
        _logger = logger;
        _controlConnectionString = configuration.GetConnectionString("Control")
            ?? configuration["ControlDatabase:ConnectionString"]
            ?? throw new InvalidOperationException("Control database connection string is not configured.");
    }

    public async Task<MigrationReport> RunControlAsync(string? scriptsRoot = null, CancellationToken ct = default)
    {
        var root = ResolveRoot(scriptsRoot);
        await EnsureJournalAsync(_controlConnectionString, ControlJournal, ct);
        return await ApplyAsync("control", _controlConnectionString, ControlJournal,
            Path.Combine(root, "control"), ct);
    }

    public async Task<MigrationReport> RunTenantAsync(TenantConnection tenant, string? scriptsRoot = null,
        CancellationToken ct = default)
    {
        var root = ResolveRoot(scriptsRoot);
        await EnsureDatabaseExistsAsync(tenant, ct);
        await EnsureJournalAsync(tenant.ConnectionString, TenantJournal, ct);
        var report = await ApplyAsync(tenant.TenantCode, tenant.ConnectionString, TenantJournal,
            Path.Combine(root, "tenant"), ct);
        return report;
    }

    public async Task<IReadOnlyList<MigrationReport>> RunAllTenantsAsync(string? scriptsRoot = null,
        CancellationToken ct = default)
    {
        var reports = new List<MigrationReport> { await RunControlAsync(scriptsRoot, ct) };
        foreach (var tenant in await _control.ListActiveConnectionsAsync(ct))
        {
            try
            {
                reports.Add(await RunTenantAsync(tenant, scriptsRoot, ct));
            }
            catch (Exception ex)
            {
                // One broken tenant must not stop the rest; the failure is surfaced and alerted on.
                _logger.LogError(ex, "Migration failed for tenant {TenantCode}. Manual follow-up required.",
                    tenant.TenantCode);
                reports.Add(new MigrationReport(tenant.TenantCode, Array.Empty<string>(),
                    new[] { $"FAILED: {ex.Message}" }));
            }
        }

        return reports;
    }

    public async Task<IReadOnlyList<string>> GetAppliedScriptsAsync(string connectionString, bool control,
        CancellationToken ct = default)
    {
        var journal = control ? ControlJournal : TenantJournal;
        await EnsureJournalAsync(connectionString, journal, ct);

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            $"SELECT [script_name] FROM [dbo].[{journal}] ORDER BY [id] ASC", connection);
        await using var reader = await command.ExecuteReaderAsync(ct);

        var names = new List<string>();
        while (await reader.ReadAsync(ct))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private async Task<MigrationReport> ApplyAsync(string target, string connectionString, string journal,
        string scriptDirectory, CancellationToken ct)
    {
        var applied = new List<string>();
        var skipped = new List<string>();

        if (!Directory.Exists(scriptDirectory))
        {
            throw new DirectoryNotFoundException($"Migration script directory not found: {scriptDirectory}");
        }

        var alreadyApplied = (await GetAppliedScriptsAsync(connectionString, journal == ControlJournal, ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.GetFiles(scriptDirectory, "*.sql").OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            if (alreadyApplied.Contains(name))
            {
                skipped.Add(name);
                continue;
            }

            var checksum = Checksum(await File.ReadAllTextAsync(file, ct));
            await ExecuteScriptAsync(connectionString, file, ct);
            await InsertJournalAsync(connectionString, journal, name, checksum, ct);
            applied.Add(name);
            _logger.LogInformation("Applied {Script} to {Target}.", name, target);
        }

        return new MigrationReport(target, applied, skipped);
    }

    private static async Task ExecuteScriptAsync(string connectionString, string file, CancellationToken ct)
    {
        var sql = await File.ReadAllTextAsync(file, ct);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);

        // SQL Server Management Studio style GO batches. Scripts are written to be idempotent.
        var batches = Regex.Split(sql, @"^\s*GO\s*;?\s*$",
            RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        foreach (var batch in batches)
        {
            if (string.IsNullOrWhiteSpace(batch))
            {
                continue;
            }

            await using var command = new SqlCommand(batch, connection) { CommandTimeout = 120 };
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task EnsureJournalAsync(string connectionString, string journal, CancellationToken ct)
    {
        var sql = $@"
IF OBJECT_ID(N'[dbo].[{journal}]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[{journal}] (
        [id] bigint IDENTITY(1,1) NOT NULL,
        [script_name] nvarchar(255) NOT NULL,
        [checksum] nvarchar(64) NOT NULL,
        [applied_at] datetime2(3) NOT NULL CONSTRAINT [DF_{journal}_applied] DEFAULT (SYSUTCDATETIME()),
        [applied_by] nvarchar(64) NOT NULL CONSTRAINT [DF_{journal}_by] DEFAULT ('migration-runner'),
        CONSTRAINT [PK_{journal}] PRIMARY KEY CLUSTERED ([id] ASC),
        CONSTRAINT [UQ_{journal}_script] UNIQUE ([script_name])
    );
END";
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertJournalAsync(string connectionString, string journal, string name,
        string checksum, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            $"INSERT INTO [dbo].[{journal}] ([script_name],[checksum],[applied_by]) VALUES (@name,@checksum,@actor)",
            connection);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@checksum", checksum);
        command.Parameters.AddWithValue("@actor", "migration-runner");
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task EnsureDatabaseExistsAsync(TenantConnection tenant, CancellationToken ct)
    {
        if (!string.Equals(tenant.DbType, "SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return; // other providers create the database out of band
        }

        var builder = new SqlConnectionStringBuilder(tenant.ConnectionString);
        var database = builder.InitialCatalog;
        if (string.IsNullOrWhiteSpace(database) || !Regex.IsMatch(database, @"^[A-Za-z0-9_]+$"))
        {
            throw new InvalidOperationException("Tenant database name is missing or unsafe.");
        }

        builder.InitialCatalog = "master";
        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(
            $"IF DB_ID(N'{database}') IS NULL CREATE DATABASE [{database}];", connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static string Checksum(string content) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private static string ResolveRoot(string? scriptsRoot)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(scriptsRoot))
        {
            candidates.Add(scriptsRoot);
            candidates.Add(Path.Combine(scriptsRoot, "db"));
        }

        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var current = new DirectoryInfo(start);
            for (var i = 0; i < 8 && current is not null; i++, current = current.Parent)
            {
                candidates.Add(Path.Combine(current.FullName, "db"));
            }
        }

        var root = candidates.FirstOrDefault(c => Directory.Exists(Path.Combine(c, "control")));
        if (root is null)
        {
            throw new DirectoryNotFoundException(
                "Cannot locate db/control. Pass scriptsRoot explicitly (Shark.MigrationRunner --root <path>).");
        }

        return root;
    }
}
