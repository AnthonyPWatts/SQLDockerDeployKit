using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace SqlParcel;

internal sealed class DatabaseClient
{
    private readonly List<string> arguments = [];
    private readonly string? passwordVariable;
    private readonly string executable;
    private readonly bool streamScript;

    public string Provider { get; }
    public string Target { get; }

    public DatabaseClient(string name, Instances.Instance instance, string database)
    {
        Provider = instance.Provider;
        DatabaseName.Validate(database, Provider);
        Target = $"{name}/{database}";
        executable = "docker";
        streamScript = true;
        arguments.AddRange(["exec", "-i", instance.Id]);
        switch (Provider)
        {
            case "sqlserver":
                // Use batch mode to avoid interactive line prompts in the history result.
                arguments.AddRange(["bash", "-ec", """
                    input=$(mktemp)
                    trap 'rm -f -- "$input"' EXIT
                    cat > "$input"
                    export SQLCMDPASSWORD="${MSSQL_SA_PASSWORD:-${SA_PASSWORD:-}}"
                    sqlcmd -b -C -S localhost -U SA -d "$1" -h -1 -W -w 4096 -f 65001 -i "$input"
                    """.ReplaceLineEndings("\n"), "sqlparcel", database]);
                break;
            case "postgres":
                arguments.AddRange(["psql", "-X", "-w", "-Atq", "-v", "ON_ERROR_STOP=1",
                    "-d", database, "-U", "postgres", "-f", "-"]);
                break;
            case "mysql":
                arguments.AddRange(["sh", "-c", """MYSQL_PWD="$MYSQL_ROOT_PASSWORD" exec mysql --batch -u root -D "$1" """,
                    "sqlparcel", database]);
                break;
            default:
                throw new ArgumentException("Unsupported instance provider.");
        }
    }

    public DatabaseClient(string provider, string server, int port, string database, string? user,
        bool integrated, bool trustCertificate)
    {
        DatabaseName.Validate(database, provider);
        if (server.Any(char.IsWhiteSpace) || server.IndexOfAny([',', '=', '/', ';', '\\']) >= 0)
            throw new ArgumentException("Specify a single host and use --port separately.");
        if (user != null && integrated)
            throw new ArgumentException("Choose --user or --integrated.");

        Provider = provider;
        Target = $"{server}:{port}/{database}";
        var portText = port.ToString(CultureInfo.InvariantCulture);
        if (provider == "sqlserver")
        {
            executable = "sqlcmd";
            arguments.AddRange(["-b", "-S", $"tcp:{server},{portText}", "-d", database, "-h", "-1", "-W", "-w", "4096", "-f", "65001"]);
            if (trustCertificate)
                arguments.Add("-C");
            if (integrated)
                arguments.Add("-E");
            else
            {
                passwordVariable = "SQLCMDPASSWORD";
                arguments.AddRange(["-U", user ?? "sa"]);
            }
            arguments.Add("-i");
        }
        else
        {
            if (integrated || trustCertificate)
                throw new ArgumentException("--integrated and --trust-server-certificate are SQL Server options.");
            executable = "psql";
            passwordVariable = "PGPASSWORD";
            arguments.AddRange(["-X", "-w", "-Atq", "-v", "ON_ERROR_STOP=1", "-h", server, "-p", portText,
                "-d", database, "-U", user ?? "postgres", "-f"]);
        }
    }

    public async Task ApplyAsync(string directory, bool execute)
    {
        var files = Scripts.ReadDirectory(directory);
        Console.WriteLine($"{(execute ? "Applying" : "Plan for")} {Target}");
        foreach (var file in files)
        {
            Console.WriteLine(file.Name);
            if (execute)
                await RunAsync(file.FullName, file.Name);
        }
        Console.WriteLine(execute ? $"Applied {files.Length} scripts." : "Plan only. Use --execute to run these scripts.");
    }

    public async Task<string> RunAsync(string path, string operation, bool capture = false)
    {
        if (passwordVariable != null && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(passwordVariable)))
            throw new InvalidOperationException($"Set {passwordVariable} before connecting.");

        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true
        };
        if (passwordVariable == null)
            start.Environment.Remove("SQLCMDPASSWORD");
        foreach (var value in arguments)
            start.ArgumentList.Add(value);
        if (!streamScript)
            start.ArgumentList.Add(path);

        using var input = streamScript ? File.OpenRead(path) : null;
        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException($"Could not start {executable}. Check that it is on PATH.", ex);
        }

        // Database client output may contain private rows or literals. Only capture internal history queries.
        var output = capture ? process.StandardOutput.ReadToEndAsync() : null;
        Task stdout = output is null ? process.StandardOutput.BaseStream.CopyToAsync(Stream.Null) : output;
        var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        async Task SendAsync()
        {
            using var stdin = process.StandardInput;
            if (input != null)
                await input.CopyToAsync(stdin.BaseStream);
        }
        await Task.WhenAll(SendAsync(), stdout, stderr, process.WaitForExitAsync());
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{executable} failed during {operation} on {Target} (exit {process.ExitCode}).");
        return output == null ? "" : await output;
    }
}
