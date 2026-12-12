namespace SqlParcel;

internal static class Scripts
{
    public static void CreateExample(string directory, string provider)
    {
        var assembly = typeof(Scripts).Assembly;
        var prefix = $"examples/{provider}/";
        var resources = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (resources.Length == 0)
            throw new InvalidOperationException($"Missing MoviesDB example for {provider}.");

        ProjectFiles.CreateDirectory(directory, staging =>
        {
            foreach (var resource in resources)
                ProjectFiles.Extract(resource, Path.Combine(staging, Path.GetFileName(resource)));
        });
        Console.WriteLine($"Created the {provider} MoviesDB example in {Path.GetFullPath(directory)}.");
    }

    public static FileInfo[] ReadDirectory(string directory, bool migrations = false)
    {
        if (!Directory.Exists(directory))
            throw new ArgumentException($"SQL directory not found: {directory}");

        var scripts = new DirectoryInfo(directory).EnumerateFiles()
            .Where(file => file.Extension.Equals(".sql", StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file.Name, StringComparer.Ordinal)
            .ToArray();
        if (scripts.Length == 0)
            throw new ArgumentException($"No SQL scripts found in {directory}.");

        foreach (var script in scripts)
        {
            if (script.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new ArgumentException($"Refusing linked script: {script.Name}");
            if (!migrations && script.Name.EndsWith(".down.sql", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("This directory includes rollback scripts. Use migrate or rollback.");
        }

        return scripts;
    }
}
