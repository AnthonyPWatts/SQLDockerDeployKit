namespace SqlParcel;

internal static class ImageBuilder
{
    public static async Task BuildAsync(string directory, string provider, string tag, string? database)
    {
        if (database != null)
            DatabaseName.Validate(database, provider);

        if (!Directory.Exists(directory))
            throw new ArgumentException($"SQL directory not found: {directory}");

        var scripts = new DirectoryInfo(directory).EnumerateFiles()
            .Where(file => file.Extension.Equals(".sql", StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file.Name, StringComparer.Ordinal)
            .ToArray();
        if (scripts.Length == 0)
            throw new ArgumentException($"No SQL scripts found in {directory}.");

        var context = Directory.CreateTempSubdirectory("sqlparcel-");
        try
        {
            var destination = context.CreateSubdirectory(provider == "sqlserver"
                ? "src/SQLScripts" : "providers/postgres/scripts");
            for (var i = 0; i < scripts.Length; i++)
            {
                var script = scripts[i];
                if (script.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new ArgumentException($"Refusing linked script: {script.Name}");

                // A fixed-width prefix preserves ordinal order across the engines' different locales.
                var filename = $"{i + 1:D8}-{Path.GetFileNameWithoutExtension(script.Name)}.sql";
                Console.WriteLine($"Adding {script.Name}");
                var copy = script.CopyTo(Path.Combine(destination.FullName, filename));
                copy.IsReadOnly = false;
                if (!OperatingSystem.IsWindows())
                    copy.UnixFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
            }

            var dockerfile = $"providers/{provider}/Dockerfile";
            Extract(context, dockerfile);
            Extract(context, $"providers/{provider}/smoke-query.sql");
            if (provider == "sqlserver")
                Extract(context, "src/entrypoint.sh");

            var arguments = new List<string> { "build", "--file", Path.Combine(context.FullName, dockerfile), "--tag", tag };
            if (database != null)
                arguments.AddRange(["--build-arg", $"SQLPARCEL_DATABASE={database}"]);
            arguments.Add(context.FullName);
            await Docker.RunAsync(arguments.ToArray());
            Console.WriteLine($"Built {tag} with {scripts.Length} scripts.");
        }
        finally
        {
            context.Delete(recursive: true);
        }
    }

    private static void Extract(DirectoryInfo context, string path)
    {
        var target = Path.Combine(context.FullName, path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using var source = typeof(ImageBuilder).Assembly.GetManifestResourceStream(path)
            ?? throw new InvalidOperationException($"Missing provider file: {path}");
        using var file = File.Create(target);
        source.CopyTo(file);
    }
}
