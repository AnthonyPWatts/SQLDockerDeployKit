using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SqlParcel;

internal sealed record Migration(int Version, string Name, string Up, string Down, string Checksum);

internal static class Migrations
{
    public static async Task RunAsync(DatabaseClient client, string directory, bool rollback, bool execute, int? targetVersion)
    {
        var changes = ReadChanges(directory);
        var sql = new MigrationSql(client.Provider);
        var work = Directory.CreateTempSubdirectory("sqlparcel-migrate-");
        try
        {
            var path = Path.Combine(work.FullName, "migration.sql");
            await File.WriteAllTextAsync(path, sql.History);
            string history = await client.RunAsync(path, "reading migration history", capture: true);
            int applied = ValidateHistory(history, changes);
            var target = TargetCount(changes, applied, rollback, targetVersion);
            int Version(int count) => count == 0 ? 0 : changes[count - 1].Version;
            Console.WriteLine($"{client.Target} is at version {Version(applied)}. Target version {Version(target)}.");

            var pending = rollback
                ? changes.Skip(target).Take(applied - target).Reverse()
                : changes.Skip(applied).Take(target - applied);
            foreach (var change in pending)
            {
                var action = $"{(rollback ? "Revert" : "Apply")} {change.Name}";
                Console.WriteLine(action);
                if (!execute)
                    continue;

                await File.WriteAllTextAsync(path, sql.Step(changes.Take(applied), change, rollback));
                await client.RunAsync(path, action);
                applied += rollback ? -1 : 1;
            }
            Console.WriteLine(execute ? $"Applied migration count: {applied}." : "Plan only. Use --execute to run this plan.");
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    private static int TargetCount(Migration[] changes, int applied, bool rollback, int? version)
    {
        if (version == null)
            return rollback ? Math.Max(0, applied - 1) : changes.Length;

        // Versions are identifiers. Gaps in the sequence are valid.
        var target = version == 0 ? 0 : Array.FindIndex(changes, change => change.Version == version) + 1;
        if (target == 0 && version != 0)
            throw new ArgumentException($"Unknown migration version {version}.");
        if (rollback && target > applied)
            throw new ArgumentException("Target is above the current version. Use migrate to move forward.");
        if (!rollback && target < applied)
            throw new ArgumentException("Target is below the current version. Use rollback to move back.");
        return target;
    }

    private static Migration[] ReadChanges(string directory)
    {
        var files = Scripts.ReadDirectory(directory, migrations: true);
        var pairs = new SortedDictionary<int, Migration>();
        var byName = files.ToDictionary(file => file.Name, StringComparer.Ordinal);
        foreach (var file in files)
        {
            var match = Regex.Match(file.Name, @"\A([0-9]{3,9})_([A-Za-z0-9_]{1,96})\.(up|down)\.sql\z");
            if (!match.Success)
                throw new ArgumentException($"Expected paired 001_name.up.sql and 001_name.down.sql files. Found {file.Name}.");

            var name = file.Name[..file.Name.IndexOf('.')];
            if (!byName.TryGetValue(name + ".up.sql", out var up) || !byName.TryGetValue(name + ".down.sql", out var down))
                throw new ArgumentException($"Missing migration pair for {name}.");
            if (file != up)
                continue;

            var version = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            if (version == 0 || pairs.ContainsKey(version))
                throw new ArgumentException($"Invalid or duplicate migration number for {name}.");

            var forward = ReadScript(up);
            var reverse = ReadScript(down);
            var bytes = Encoding.UTF8.GetBytes($"{name}\0{forward}\0{reverse}");
            pairs.Add(version, new Migration(version, name, forward, reverse, Convert.ToHexString(SHA256.HashData(bytes))));
        }
        return pairs.Values.ToArray();
    }

    private static string ReadScript(FileInfo file)
    {
        var text = File.ReadAllText(file.FullName, new UTF8Encoding(false, true)).ReplaceLineEndings("\n");
        if (string.IsNullOrWhiteSpace(text) || text.Contains('\0'))
            throw new ArgumentException($"Empty or invalid migration: {file.Name}");
        // Guard against common mistakes. Migrations must be reviewed, trusted, transactional SQL.
        if (Regex.IsMatch(text, @"(?im)(?:^|;)\s*(?:[:\\!]|(?:use|commit|rollback|begin\s+tran(?:saction)?|start\s+transaction)\b)"))
            throw new ArgumentException($"Migration {file.Name} must leave transaction and connection control to SQLParcel.");
        return text;
    }

    private static int ValidateHistory(string history, Migration[] changes)
    {
        var lines = history.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0 || lines[^1] != "SQLPARCEL_END")
            throw new InvalidOperationException("Incomplete migration history. No changes applied.");

        for (int i = 0; i < lines.Length - 1; i++)
        {
            if (i >= changes.Length || lines[i] != $"{changes[i].Version}|{changes[i].Name}|{changes[i].Checksum}")
                throw new InvalidOperationException($"Migration history differs at position {i + 1}. Restore the original files before continuing.");
        }
        return lines.Length - 1;
    }
}
