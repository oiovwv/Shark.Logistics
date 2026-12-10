using System.Reflection;
using System.Text;
using SqlSugar;
using Shark.Platform.Application.Abstractions;

namespace Shark.Platform.Infrastructure.Persistence;

/// <summary>
/// Creates a request-scoped ISqlSugarClient. No global SqlSugarScope singleton (docs 1.3.3).
/// PascalCase CLR properties map to snake_case columns; explicit [SugarColumn] wins.
/// </summary>
public static class SqlSugarClientFactory
{
    public static ISqlSugarClient Create(TenantConnection connection) =>
        Create(connection.ConnectionString, connection.DbType);

    public static ISqlSugarClient Create(string connectionString, string dbType)
    {
        var config = new ConnectionConfig
        {
            ConnectionString = connectionString,
            DbType = ParseDbType(dbType),
            IsAutoCloseConnection = true,
            InitKeyType = InitKeyType.Attribute,
            ConfigureExternalServices = new ConfigureExternalServices
            {
                EntityService = (property, column) =>
                {
                    if (property.GetCustomAttributes(typeof(SugarColumn), true).Length > 0)
                    {
                        return; // explicit mapping on generated entities
                    }

                    column.DbColumnName = ToSnakeCase(property.Name);
                    if (property.Name == "Id")
                    {
                        column.IsPrimarykey = true;
                    }
                }
            }
        };

        return new SqlSugarClient(config);
    }

    public static DbType ParseDbType(string? dbType) => dbType?.Trim().ToLowerInvariant() switch
    {
        "mysql" => DbType.MySql,
        "postgresql" or "pgsql" => DbType.PostgreSQL,
        "sqlite" => DbType.Sqlite,
        "oracle" => DbType.Oracle,
        "sqlserver" or null or "" => DbType.SqlServer,
        _ => throw new ArgumentOutOfRangeException(nameof(dbType), $"Unsupported database type '{dbType}'.")
    };

    public static string ToSnakeCase(string name)
    {
        var result = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var ch = name[i];
            if (char.IsUpper(ch) && i > 0 &&
                (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                result.Append('_');
            }

            result.Append(char.ToLowerInvariant(ch));
        }

        return result.ToString();
    }
}

/// <summary>Control database connection. Always separate from the tenant ISqlSugarClient.</summary>
public sealed class ControlDb
{
    public ControlDb(string connectionString, string dbType = "SqlServer")
    {
        Client = SqlSugarClientFactory.Create(connectionString, dbType);
    }

    public ISqlSugarClient Client { get; }
}
