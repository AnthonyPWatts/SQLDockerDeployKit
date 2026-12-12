using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using SqlParcel;

const string usage = """
    sqlparcel init <new-directory> --provider sqlserver|postgres|mysql
    sqlparcel build <directory> --provider sqlserver|postgres|mysql --tag <image:tag> [--database <name>]
        [--no-cache] [--start <instance> [--port <host-port>] [--timeout <seconds>]]
    sqlparcel start <image:tag> --name <instance> [--port <host-port>] [--timeout <seconds>]
    sqlparcel list [--json]
    sqlparcel reset <instance> [--timeout <seconds>]
    sqlparcel snapshot <instance> --database <name> --tag <image:tag> [--timeout <seconds>]
    sqlparcel remove <instance>
    sqlparcel apply|migrate|rollback <directory> --instance <name> --database <name> [--execute]
    sqlparcel apply|migrate|rollback <directory> --provider sqlserver|postgres --server <host> --database <name>
        [--port <port>] [--user <user> | --integrated] [--trust-server-certificate] [--execute]
    sqlparcel azure <image> --provider sqlserver|postgres --output <file> [--format arm|tfvars]
    sqlparcel azure <image> --provider sqlserver|postgres --format terraform --output <new-directory> [--database <name>]
    sqlparcel azure <image> --provider sqlserver|postgres --mode what-if|deploy --subscription <id> --resource-group <group> --name <container-group>

    On build, --database creates a database and runs every script there. Omit for existing demo scripts.
    Snapshot stores one database in a local image. Only use data you can safely share.
    apply lists scripts. migrate and rollback read database history. Only --execute writes changes.
    Use --to <version> with migrate or rollback. Without it migrate applies all and rollback reverts one.
    Start and reset read MSSQL_SA_PASSWORD (or SA_PASSWORD), POSTGRES_PASSWORD or MYSQL_ROOT_PASSWORD.
    Ports are private unless requested. Use --port 0 for an available loopback port.
    The default readiness timeout is 180 seconds. Reset and remove discard instance data.
    """;

if (args is ["--version"])
{
    Console.WriteLine(typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion);
    return 0;
}

if (args is [] or ["--help"] or ["-h"] or ["help"])
{
    Console.WriteLine(usage);
    return 0;
}

try
{
    if (args is ["list"] or ["list", "--json"])
    {
        await InstanceList.PrintAsync(json: args.Length == 2);
        return 0;
    }

    if (args.Length < 2 || args[1].StartsWith('-'))
        throw new ArgumentException(usage);

    var options = new Dictionary<string, string>();
    for (int i = 2; i < args.Length; i++)
    {
        var key = args[i];
        if (!key.StartsWith("--", StringComparison.Ordinal) || options.ContainsKey(key))
            throw new ArgumentException(usage);
        if (key is "--integrated" or "--trust-server-certificate" or "--execute" or "--no-cache")
        {
            options.Add(key, "true");
            continue;
        }
        if (++i == args.Length || args[i].StartsWith('-') || string.IsNullOrWhiteSpace(args[i]))
            throw new ArgumentException($"Missing value for {key}.");
        options.Add(key, args[i]);
    }

    string Required(string key) => options.Remove(key, out var value)
        ? value : throw new ArgumentException($"Missing {key}.");

    int Number(string key, int min, int max, int fallback)
    {
        if (!options.Remove(key, out var value))
            return fallback;

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ||
            number < min || number > max)
            throw new ArgumentException($"{key} must be between {min} and {max}.");

        return number;
    }

    void CheckOptions()
    {
        if (options.Count != 0)
            throw new ArgumentException($"Unexpected option {options.Keys.First()}.");
    }

    string Provider(bool local = false) => Required("--provider").ToLowerInvariant() switch
    {
        "sqlserver" => "sqlserver",
        "postgresql" or "postgres" => "postgres",
        "mysql" when local => "mysql",
        "mysql" => throw new ArgumentException($"MySQL does not support {args[0]}. Use a local build."),
        _ when local => throw new ArgumentException("Choose sqlserver, postgres or mysql."),
        _ => throw new ArgumentException("Choose sqlserver or postgres.")
    };

    if (args[0] is "apply" or "migrate" or "rollback")
    {
        var database = Required("--database");
        var execute = options.Remove("--execute");
        int? target = args[0] != "apply" && options.ContainsKey("--to") ? Number("--to", 0, 999999999, 0) : null;
        DatabaseClient client;
        if (options.Remove("--instance", out var instanceName))
        {
            CheckOptions();
            var instance = await Instances.FindHealthyAsync(instanceName);
            if (instance.Provider == "mysql" && args[0] != "apply")
                throw new ArgumentException("MySQL instances support apply only. Transactional migrations require SQL Server or PostgreSQL.");
            client = new DatabaseClient(instanceName, instance, database);
        }
        else
        {
            var provider = Provider();
            var server = Required("--server");
            var serverPort = Number("--port", 1, 65535, provider == "sqlserver" ? 1433 : 5432);
            options.Remove("--user", out var user);
            var integrated = options.Remove("--integrated");
            var trustCertificate = options.Remove("--trust-server-certificate");
            CheckOptions();
            client = new DatabaseClient(provider, server, serverPort, database, user, integrated, trustCertificate);
        }
        if (args[0] == "apply")
            await client.ApplyAsync(args[1], execute);
        else
            await Migrations.RunAsync(client, args[1], args[0] == "rollback", execute, target);
        return 0;
    }

    if (args[0] == "azure")
    {
        var provider = Provider();
        options.Remove("--mode", out var mode);
        if (mode is null or "render")
        {
            var output = Required("--output");
            options.Remove("--format", out var format);
            options.Remove("--database", out var database);
            CheckOptions();
            Azure.Write(args[1], provider, format ?? "arm", output, database: database);
        }
        else
        {
            var subscription = Required("--subscription");
            var group = Required("--resource-group");
            var container = Required("--name");
            CheckOptions();
            await Azure.DeployAsync(args[1], provider, mode, subscription, group, container);
        }
        return 0;
    }

    if (args[0] == "init")
    {
        var provider = Provider(local: true);
        CheckOptions();
        Scripts.CreateExample(args[1], provider);
        return 0;
    }

    if (args[0] == "build")
    {
        var provider = Provider(local: true);
        var tag = Required("--tag");
        options.Remove("--database", out var database);
        var noCache = options.Remove("--no-cache");
        options.Remove("--start", out var startName);
        int startPort = startName == null ? -1 : Number("--port", 0, 65535, -1);
        int startTimeout = startName == null ? 0 : Number("--timeout", 1, 86400, 180);
        CheckOptions();
        if (startName != null)
        {
            Instances.ValidateName(startName);
            Instances.StartSettings(provider, tag, startName);
        }
        var imageId = await ImageBuilder.BuildAsync(args[1], provider, tag, database, noCache);
        if (startName != null)
            await Instances.StartAsync(startName, imageId, startPort, startTimeout);
        return 0;
    }

    var name = args[0] == "start" ? Required("--name") : args[1];
    Instances.ValidateName(name);

    int port = args[0] == "start" ? Number("--port", 0, 65535, -1) : -1;
    int timeout = args[0] == "remove" ? 0 : Number("--timeout", 1, 86400, 180);
    if (args[0] == "snapshot")
    {
        var database = Required("--database");
        var tag = Required("--tag");
        CheckOptions();
        await Snapshots.CreateAsync(name, database, tag, timeout);
        return 0;
    }
    CheckOptions();

    switch (args[0])
    {
        case "start":
            await Instances.StartAsync(name, args[1], port, timeout);
            break;
        case "reset":
            await Instances.ResetAsync(name, timeout);
            break;
        case "remove":
            await Instances.RemoveAsync(name);
            break;
        default:
            throw new ArgumentException(usage);
    }

    return 0;
}
catch (ArgumentException e)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception or TimeoutException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
