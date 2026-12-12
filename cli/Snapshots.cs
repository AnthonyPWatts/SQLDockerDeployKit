namespace SqlParcel;

internal static class Snapshots
{
    public static async Task CreateAsync(string name, string database, string tag, int timeout)
    {
        var source = await Instances.FindAsync(name);
        if (source.Provider is not ("sqlserver" or "postgres"))
            throw new ArgumentException($"Snapshots are unavailable for {source.Provider}.");
        DatabaseName.Validate(database, source.Provider);
        if (await Docker.RunAsync("inspect", "--format", "{{.State.Health.Status}}", source.Id) != "healthy")
            throw new InvalidOperationException("Wait for the source to be healthy before taking a snapshot.");

        var context = Directory.CreateTempSubdirectory("sqlparcel-snapshot-");
        var candidate = $"sqlparcel-verify:{Guid.NewGuid():N}";
        try
        {
            Console.WriteLine($"Exporting {database} from {name}. The resulting image contains the database contents.");
            await ExportAsync(source, context, database);
            await BuildAsync(source.Provider, context, database, candidate);
            try
            {
                Console.WriteLine("Restoring into a fresh, private container for verification.");
                await VerifyAsync(source.Provider, database, candidate, timeout);
                await Docker.RunAsync("image", "tag", candidate, tag);
                Console.WriteLine($"Verified local snapshot {tag}.");
            }
            finally
            {
                await Docker.RunAsync("image", "rm", candidate);
            }
        }
        finally
        {
            context.Delete(recursive: true);
        }
    }

    private static async Task ExportAsync(Instances.Instance source, DirectoryInfo context, string database)
    {
        var path = $"/tmp/sqlparcel-{Guid.NewGuid():N}.backup";
        try
        {
            if (source.Provider == "sqlserver")
            {
                await SqlServerAsync(source.Id, "master", $"""
                    BACKUP DATABASE [{database}] TO DISK=N'{path}' WITH COPY_ONLY, CHECKSUM;
                    RESTORE VERIFYONLY FROM DISK=N'{path}' WITH CHECKSUM;
                    """);
            }
            else
            {
                await Docker.RunAsync("exec", "--user", "postgres", source.Id, "pg_dump", "-U", "postgres",
                    "-d", database, "--format=custom", "--no-owner", "--no-privileges", "--file", path);
                await Docker.RunAsync("exec", "--user", "postgres", source.Id, "pg_restore",
                    "--list", "--file", "/dev/null", path);
            }

            await Docker.RunAsync("cp", $"{source.Id}:{path}", Path.Combine(context.FullName, "database.backup"));
        }
        finally
        {
            await Docker.RunAsync("exec", source.Id, "rm", "-f", "--", path);
        }
    }

    private static async Task BuildAsync(string provider, DirectoryInfo context, string database, string candidate)
    {
        const string copy = "COPY --chmod=0444 database.backup /tmp/database.backup";
        if (provider == "sqlserver")
        {
            var scripts = context.CreateSubdirectory("src/SQLScripts");
            await File.WriteAllTextAsync(Path.Combine(scripts.FullName, "001_restore.sql"), $"""
                IF DB_ID(N'{database}') IS NULL
                    RESTORE DATABASE [{database}] FROM DISK=N'/tmp/database.backup' WITH CHECKSUM;
                GO
                """);
            // Restore creates the database. Don't initialise an empty one before the restore.
            await ImageBuilder.BuildContextAsync(context, provider, candidate, null, copy);
        }
        else
        {
            var scripts = context.CreateSubdirectory("providers/postgres/scripts");
            await File.WriteAllTextAsync(Path.Combine(scripts.FullName, "002_check.sql"), "SELECT 1;");
            await File.WriteAllTextAsync(Path.Combine(context.FullName, "restore.sh"),
                "#!/bin/sh\nexec pg_restore --exit-on-error --single-transaction --no-owner --no-privileges " +
                "-U \"$POSTGRES_USER\" -d \"$POSTGRES_DB\" /tmp/database.backup\n");
            await ImageBuilder.BuildContextAsync(context, provider, candidate, database,
                copy + "\nCOPY --chmod=0555 restore.sh /docker-entrypoint-initdb.d/001_restore.sh");
        }
    }

    private static async Task VerifyAsync(string provider, string database, string image, int timeout)
    {
        var password = provider == "sqlserver" ? "MSSQL_SA_PASSWORD" : "POSTGRES_PASSWORD";
        var id = await Docker.CreateVerifierAsync(image, password);
        try
        {
            await Instances.WaitForReadyAsync(id, "Snapshot verifier", timeout);
            if (provider == "sqlserver")
                await SqlServerAsync(id, database, "DBCC CHECKDB WITH PHYSICAL_ONLY, NO_INFOMSGS;");
            else
                await Docker.RunAsync("exec", id, "psql", "-X", "-v", "ON_ERROR_STOP=1",
                    "-U", "postgres", "-d", database, "-c", "SELECT 1;");
        }
        finally
        {
            await Docker.RunAsync("rm", "--force", "--volumes", id);
        }
    }

    private static Task<string> SqlServerAsync(string id, string database, string query) =>
        Docker.RunAsync("exec", id, "bash", "-c",
            """export SQLCMDPASSWORD="${MSSQL_SA_PASSWORD:-${SA_PASSWORD:-}}"; exec sqlcmd -b -C -S localhost -U SA -d "$1" -Q "$2" """,
            "sqlparcel", database, query);
}
