namespace SqlParcel;

internal static class Scripts
{
    public static void CreateExample(string directory, string provider)
    {
        var target = new DirectoryInfo(directory);
        if (target.Parent == null || target.Exists || File.Exists(target.FullName))
            throw new ArgumentException("Choose a new directory for the MoviesDB example.");

        var assembly = typeof(Scripts).Assembly;
        var prefix = $"examples/{provider}/";
        var resources = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (resources.Length == 0)
            throw new InvalidOperationException($"Missing MoviesDB example for {provider}.");

        // Stage alongside the destination. A competing writer must never lose an existing file.
        var staging = target.Parent.CreateSubdirectory($".sqlparcel-init-{Guid.NewGuid():N}");
        try
        {
            foreach (var resource in resources)
            {
                var filename = Path.GetFileName(resource);
                using var source = assembly.GetManifestResourceStream(resource)!;
                using var output = File.Open(Path.Combine(staging.FullName, filename), FileMode.CreateNew);
                source.CopyTo(output);
            }
            Directory.Move(staging.FullName, target.FullName);
        }
        finally
        {
            if (Directory.Exists(staging.FullName))
                staging.Delete(recursive: true);
        }
        Console.WriteLine($"Created the {provider} MoviesDB example in {target.FullName}.");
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
