using System.Text.RegularExpressions;
using Shark.ContractTests.Support;
using Xunit;

namespace Shark.ContractTests;

public class DatabaseScriptContractTests
{
    private static readonly string[] CommonColumns =
    {
        "id", "create_time", "create_by", "modify_time", "modify_by", "version", "is_deleted"
    };

    private static readonly string[] JournalTables = { "plt_schema_migration", "schema_migration" };

    [Fact]
    public void ScriptsAreVersionedOrderedAndImmutable()
    {
        foreach (var folder in new[] { "control", "tenant" })
        {
            var files = RepoFiles.SourceFiles("db", "*.sql")
                .Where(f => f.Replace('\\', '/').Contains("/db/" + folder + "/"))
                .Select(Path.GetFileName)
                .Cast<string>()
                .ToArray();

            Assert.NotEmpty(files);
            var numbers = files.Select(f => int.Parse(f[..3])).OrderBy(n => n).ToArray();
            Assert.Equal(Enumerable.Range(1, files.Length).ToArray(), numbers);
            Assert.Equal(files.Length, files.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }

        var all = RepoFiles.SourceFiles("db", "*.sql").ToArray();
        Assert.Equal(all.Length, all.Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(all, file =>
        {
            var sql = File.ReadAllText(file);
            Assert.Contains("Target:", sql);
            Assert.DoesNotContain("DROP TABLE", sql);
            Assert.DoesNotContain("ALTER TABLE", sql);
            Assert.DoesNotContain("TRUNCATE TABLE", sql);
        });
    }

    [Fact]
    public void EveryBusinessTableHasTheSevenCommonColumns()
    {
        var tables = RepoFiles.SqlTables();
        Assert.True(tables.Count >= 50);

        foreach (var (table, columns) in tables.Where(t => !JournalTables.Contains(t.Key)))
        {
            foreach (var column in CommonColumns)
            {
                Assert.True(columns.Contains(column), $"{table} is missing common column {column}");
            }
        }
    }

    [Fact]
    public void StockLedgerAndSnapshotHaveTheirUniquenessGuards()
    {
        var sql = string.Join("\n", RepoFiles.SourceFiles("db", "*.sql").Select(File.ReadAllText));

        Assert.Contains("ux_wms_stock_txn_2", sql);
        Assert.Matches(@"CREATE UNIQUE NONCLUSTERED INDEX \[ux_wms_stock_txn_2\].*\[idempotency_key\]", sql);
        Assert.Matches(
            @"CREATE UNIQUE NONCLUSTERED INDEX \[ux_wms_stock_snapshot_1\].*\[warehouse_id\].*\[owner_id\].*\[sku_id\].*\[batch_no\].*\[location_id\]",
            sql);
        Assert.Contains("[batch_no] nvarchar(64) NOT NULL", sql); // never NULL: unique index semantics
        Assert.DoesNotContain("available decimal", sql); // available is computed, never persisted
    }

    [Fact]
    public void EntitiesAndScriptsAreGeneratedFromTheSameMetadata()
    {
        var sql = RepoFiles.SqlTables();
        var entities = RepoFiles.EntityTables();

        Assert.Equal(55, entities.Count);
        foreach (var (table, columns) in entities)
        {
            Assert.True(sql.TryGetValue(table, out var sqlColumns), $"No CREATE TABLE for entity {table}");
            Assert.Empty(columns.Except(sqlColumns)); // every entity column exists in the script
        }

        var extra = sql.Keys.Except(entities.Keys).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { "plt_schema_migration", "schema_migration" },
            extra.Select(x => x.ToLowerInvariant()).OrderBy(x => x).ToArray());
    }

    [Fact]
    public void NoRuntimeCodeFirstAnywhereInSource()
    {
        foreach (var file in RepoFiles.SourceFiles("src", "*.cs"))
        {
            var source = File.ReadAllText(file);
            Assert.DoesNotContain(".CodeFirst", source);
            Assert.DoesNotContain("InitTables(", source);
        }
    }

    [Fact]
    public void StatusColumnsAreStringsNotNumbers()
    {
        var sql = string.Join("\n", RepoFiles.SourceFiles("db", "*.sql").Select(File.ReadAllText));
        Assert.Contains("[status] nvarchar(32)", sql);

        var numericStatus = Regex.IsMatch(sql, @"\[status\]\s+(int|bigint|tinyint|smallint)\b",
            RegexOptions.IgnoreCase);
        Assert.False(numericStatus);
    }
}
