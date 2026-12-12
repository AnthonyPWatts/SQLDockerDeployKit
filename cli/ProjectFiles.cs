namespace SqlParcel;

internal static class ProjectFiles
{
    public static void CreateDirectory(string directory, Action<string> populate)
    {
        var target = new DirectoryInfo(directory);
        if (target.Parent == null || target.Exists || File.Exists(target.FullName))
            throw new ArgumentException($"Choose a new directory. {target.FullName} already exists.");

        // Stage alongside the destination. A competing writer must never lose an existing file.
        var staging = target.Parent.CreateSubdirectory($".sqlparcel-init-{Guid.NewGuid():N}");
        try
        {
            populate(staging.FullName);
            Directory.Move(staging.FullName, target.FullName);
        }
        finally
        {
            if (Directory.Exists(staging.FullName))
                staging.Delete(recursive: true);
        }
    }

    public static void Extract(string resource, string path)
    {
        using var source = typeof(ProjectFiles).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing embedded file {resource}.");
        using var output = File.Open(path, FileMode.CreateNew);
        source.CopyTo(output);
    }
}
