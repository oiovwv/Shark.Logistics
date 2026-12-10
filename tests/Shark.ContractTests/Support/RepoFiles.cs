using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Shark.ContractTests.Support;

public static class RepoFiles
{
    /// <summary>
    /// Uses the compile-time source path so the contract tests still find the repository root
    /// when test binaries are emitted outside the repository (for example --artifacts-path).
    /// </summary>
    public static string Root([CallerFilePath] string callerFilePath = "")
    {
        var start = string.IsNullOrWhiteSpace(callerFilePath)
            ? AppContext.BaseDirectory
            : Path.GetDirectoryName(callerFilePath)!;
        var current = new DirectoryInfo(start);
        for (var i = 0; i < 10 && current is not null; i++, current = current.Parent)
        {
            if (File.Exists(Path.Combine(current.FullName, "Shark.sln")))
            {
                return current.FullName;
            }
        }

        throw new DirectoryNotFoundException("Cannot locate the repository root (Shark.sln).");
    }

    public static IReadOnlyList<string> SourceFiles(string folder, string pattern) =>
        Directory.GetFiles(Path.Combine(Root(), folder), pattern, SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                        !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();

    /// <summary>Tables and their columns parsed from CREATE TABLE blocks in the versioned scripts.</summary>
    public static Dictionary<string, HashSet<string>> SqlTables()
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in SourceFiles("db", "*.sql"))
        {
            var sql = File.ReadAllText(file);
            foreach (Match match in Regex.Matches(sql,
                         @"CREATE TABLE \[dbo\]\.\[([^\]]+)\] \((.*?)\n    \);", RegexOptions.Singleline))
            {
                var name = match.Groups[1].Value;
                if (!result.TryGetValue(name, out var columns))
                {
                    columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    result[name] = columns;
                }

                foreach (Match column in Regex.Matches(match.Groups[2].Value,
                             @"^\s*\[([a-z0-9_]+)\]", RegexOptions.Multiline))
                {
                    columns.Add(column.Groups[1].Value);
                }
            }
        }

        return result;
    }

    public static Dictionary<string, HashSet<string>> EntityTables()
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var common = new[]
        {
            "id", "create_time", "create_by", "modify_time", "modify_by", "version", "is_deleted"
        };

        foreach (var file in SourceFiles("src", "*.cs"))
        {
            var source = File.ReadAllText(file);
            var table = Regex.Match(source, @"SugarTable\(""([^""]+)""\)");
            if (!table.Success)
            {
                continue;
            }

            if (!result.TryGetValue(table.Groups[1].Value, out var columns))
            {
                columns = new HashSet<string>(common, StringComparer.OrdinalIgnoreCase);
                result[table.Groups[1].Value] = columns;
            }

            foreach (Match column in Regex.Matches(source, @"SugarColumn\(ColumnName = ""([^""]+)""\)"))
            {
                columns.Add(column.Groups[1].Value);
            }
        }

        return result;
    }
}
