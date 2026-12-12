using System.Globalization;
using System.Text.RegularExpressions;

namespace SqlParcel;

internal static class Instances
{
    private const string Owner = "io.sqlparcel.instance";
    private const string HostPort = "io.sqlparcel.port";

    internal sealed record Instance(string Id, string Image, int Port, string Provider);

    internal static void ValidateName(string name)
    {
        if (!Regex.IsMatch(name, @"\A[a-zA-Z0-9][a-zA-Z0-9_.-]+\z"))
            throw new ArgumentException("Use a Docker container name with at least two characters.");
    }

    internal static async Task<Instance> FindHealthyAsync(string name)
    {
        ValidateName(name);
        var instance = await FindAsync(name);
        var health = await Docker.RunAsync("container", "inspect", "--format",
            "{{if .State.Health}}{{.State.Health.Status}}{{end}}", instance.Id);
        if (health != "healthy")
            throw new InvalidOperationException($"Wait for {name} to be healthy before using it.");
        return instance;
    }

    private static async Task<Instance> FindAsync(string name)
    {
        // Docker accepts partial IDs as well as names. Check both the exact name and
        // the per-instance label, then use the immutable ID for destructive commands.
        const string format = """{{.Id}}|{{.Name}}|{{.Image}}|{{index .Config.Labels "io.sqlparcel.instance"}}|{{index .Config.Labels "io.sqlparcel.port"}}|{{index .Config.Labels "io.sqlparcel.provider"}}""";
        var fields = (await Docker.RunAsync("container", "inspect", "--format", format, name)).Split('|');
        if (fields.Length != 6 || fields[1] != "/" + name || fields[3] != name ||
            !int.TryParse(fields[4], CultureInfo.InvariantCulture, out var port) || port is < -1 or > 65535)
            throw new InvalidOperationException($"Refusing to modify {name}. It is not a SQLParcel instance.");

        return new Instance(fields[0], fields[2], port, fields[5]);
    }

    public static async Task RemoveAsync(string name)
    {
        var instance = await FindAsync(name);
        await DeleteAsync(instance.Id);
        Console.WriteLine($"Removed {name}.");
    }

    private static Task<string> DeleteAsync(string id) => Docker.RunAsync("rm", "--force", "--volumes", id);

    public static async Task ResetAsync(string name, int timeout)
    {
        var instance = await FindAsync(name);
        await StartAsync(name, instance.Image, instance.Port, timeout, instance.Id);
    }

    internal static (string Password, int DatabasePort) StartSettings(string? provider, string image, string name)
    {
        var (password, databasePort) = provider switch
        {
            "sqlserver" => (HasValue("MSSQL_SA_PASSWORD") || !HasValue("SA_PASSWORD")
                ? "MSSQL_SA_PASSWORD" : "SA_PASSWORD", 1433),
            "postgres" => ("POSTGRES_PASSWORD", 5432),
            "mysql" => ("MYSQL_ROOT_PASSWORD", 3306),
            _ => throw new InvalidOperationException($"Build {image} with SQLParcel before starting it.")
        };
        if (!HasValue(password))
            throw new InvalidOperationException($"Set {password} in the environment before starting {name}.");
        return (password, databasePort);
    }

    public static async Task StartAsync(string name, string image, int port, int timeout, string? replaceId = null)
    {
        const string format = """{{.Id}}|{{index .Config.Labels "io.sqlparcel.provider"}}""";
        var fields = (await Docker.RunAsync("image", "inspect", "--format", format, image)).Split('|');
        var (password, databasePort) = StartSettings(fields.ElementAtOrDefault(1), image, name);

        var arguments = new List<string>
        {
            "create", "--pull", "never", "--env", password,
            "--label", $"{Owner}={name}", "--label", $"{HostPort}={port}"
        };
        if (replaceId == null)
            arguments.AddRange(["--name", name]);
        if (port >= 0)
            arguments.AddRange(["--publish", $"127.0.0.1:{(port == 0 ? "" : port.ToString(CultureInfo.InvariantCulture))}:{databasePort}"]);
        arguments.Add(fields[0]);

        var id = await Docker.RunAsync(arguments.ToArray());
        string endpoint;
        try
        {
            // A fixed binding must be released before Docker can start its replacement.
            // Never automatically replay initialisation scripts on the original data.
            if (replaceId != null && port > 0)
                await Docker.RunAsync("stop", replaceId);

            await WaitForReadyAsync(id, name, timeout);
            endpoint = port < 0 ? "" : " on " + await Docker.RunAsync("port", id, $"{databasePort}/tcp");
            if (replaceId != null)
                await SwitchNameAsync(name, replaceId, id);
        }
        catch
        {
            if (replaceId != null && port > 0)
                Console.Error.WriteLine($"The original container {replaceId} may be stopped. Review its startup scripts before restarting.");
            await DeleteAsync(id);
            throw;
        }

        // After the handover, a cleanup error must never remove the healthy instance.
        if (replaceId != null)
            await DeleteAsync(replaceId);
        Console.WriteLine($"{name} is ready{endpoint}.");
    }

    private static async Task SwitchNameAsync(string name, string original, string replacement)
    {
        await Docker.RunAsync("rename", original, $"sqlparcel-previous-{Guid.NewGuid():N}");
        try
        {
            await Docker.RunAsync("rename", replacement, name);
        }
        catch
        {
            await Docker.RunAsync("rename", original, name);
            throw;
        }
    }

    private static bool HasValue(string variable) => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(variable));

    internal static async Task WaitForReadyAsync(string id, string name, int timeout)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(timeout));
        var token = deadline.Token;
        try
        {
            await Docker.RunAsync(token, "start", id);
            while (true)
            {
                var state = await Docker.RunAsync(token, "inspect", "--format",
                    "{{.State.Status}} {{if .State.Health}}{{.State.Health.Status}}{{end}}", id);
                if (state == "running healthy")
                    return;

                if (!state.StartsWith("running ", StringComparison.Ordinal))
                {
                    // Only report the script name. Logs can contain arbitrary SQL and data.
                    var logs = await Docker.RunAsync(token, "logs", "--tail", "200", id);
                    var script = logs.Split('\n').LastOrDefault(line =>
                        line.StartsWith("Executing /tmp/app/src/SQLScripts/", StringComparison.Ordinal) ||
                        line.Contains(" running /docker-entrypoint-initdb.d/", StringComparison.Ordinal));
                    var reason = script == null ? "Check the runtime credentials and engine requirements."
                        : $"Script failed: {Path.GetFileName(script.TrimEnd())}";
                    throw new InvalidOperationException($"{name} stopped during initialisation. {reason}");
                }

                await Task.Delay(500, token);
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            throw new TimeoutException($"{name} did not become ready within {timeout} seconds.");
        }
    }
}
