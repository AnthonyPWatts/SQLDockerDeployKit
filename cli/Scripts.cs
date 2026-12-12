namespace SqlParcel;

internal static class Scripts
{
    public static FileInfo[] ReadDirectory(string directory)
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
            if (script.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new ArgumentException($"Refusing linked script: {script.Name}");

        return scripts;
    }
}
