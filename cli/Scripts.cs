namespace SqlParcel;

internal static class Scripts
{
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
