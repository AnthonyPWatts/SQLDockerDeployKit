namespace SqlParcel;

internal static class ImageBuilder
{
    public static async Task<string> BuildAsync(string directory, string provider, string tag, string? database, bool noCache)
    {
        if (database != null)
            DatabaseName.Validate(database, provider);

        var scripts = Scripts.ReadDirectory(directory);
        var context = Directory.CreateTempSubdirectory("sqlparcel-");
        try
        {
            var destination = context.CreateSubdirectory(provider == "sqlserver"
                ? "src/SQLScripts" : $"providers/{provider}/scripts");
            for (var i = 0; i < scripts.Length; i++)
            {
                var script = scripts[i];
                // A fixed-width prefix preserves ordinal order across the engines' different locales.
                var filename = $"{i + 1:D8}-{Path.GetFileNameWithoutExtension(script.Name)}.sql";
                Console.WriteLine($"Adding {script.Name}");
                var copy = script.CopyTo(Path.Combine(destination.FullName, filename));
                copy.IsReadOnly = false;
                if (!OperatingSystem.IsWindows())
                    copy.UnixFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
            }

            var id = await BuildContextAsync(context, provider, tag, database, noCache: noCache);
            Console.WriteLine($"Built {tag} with {scripts.Length} scripts.");
            return id;
        }
        finally
        {
            context.Delete(recursive: true);
        }
    }

    internal static async Task<string> BuildContextAsync(DirectoryInfo context, string provider, string tag,
        string? database, string? extraInstructions = null, bool noCache = false)
    {
        var dockerfile = $"providers/{provider}/Dockerfile";
        Extract(context, dockerfile);
        Extract(context, $"providers/{provider}/smoke-query.sql");
        if (provider == "sqlserver")
            Extract(context, "src/entrypoint.sh");

        var path = Path.Combine(context.FullName, dockerfile);
        if (extraInstructions != null)
            await File.AppendAllTextAsync(path, "\n" + extraInstructions + "\n");
        // The tag might move between building and starting. Keep the ID from this build.
        var idFile = Path.Combine(context.FullName, "image.id");
        var arguments = new List<string> { "build", "--file", path, "--tag", tag, "--iidfile", idFile };
        if (noCache)
            arguments.Add("--no-cache");
        if (database != null)
            arguments.AddRange(["--build-arg", $"SQLPARCEL_DATABASE={database}"]);
        arguments.Add(context.FullName);
        await Docker.RunAsync(arguments.ToArray());
        return (await File.ReadAllTextAsync(idFile)).Trim();
    }

    private static void Extract(DirectoryInfo context, string path)
    {
        var target = Path.Combine(context.FullName, path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        ProjectFiles.Extract(path, target);
    }
}
