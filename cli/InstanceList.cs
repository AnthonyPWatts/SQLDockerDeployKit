using System.Text.Json;
using System.Text.Json.Serialization;

namespace SqlParcel;

internal sealed record InstanceStatus(string Name, string Provider, string State, string? Health,
    string ImageId, string? Endpoint);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<InstanceStatus>))]
internal partial class InstanceListJson : JsonSerializerContext;

internal static class InstanceList
{
    public static async Task PrintAsync(bool json)
    {
        var items = await ReadAsync();
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(items, InstanceListJson.Default.ListInstanceStatus));
            return;
        }

        if (items.Count == 0)
        {
            Console.WriteLine("No SQLParcel instances.");
            return;
        }

        var width = Math.Max(4, items.Max(item => item.Name.Length));
        Console.WriteLine($"{"NAME".PadRight(width)}  {"PROVIDER",-10}  {"STATE",-10}  {"HEALTH",-10}  ENDPOINT");
        foreach (var item in items)
            Console.WriteLine($"{item.Name.PadRight(width)}  {item.Provider,-10}  {item.State,-10}  {item.Health ?? "-",-10}  {item.Endpoint ?? "-"}");
    }

    private static async Task<List<InstanceStatus>> ReadAsync()
    {
        var ids = await Docker.RunAsync("container", "ls", "--all", "--quiet", "--no-trunc",
            "--filter", "label=io.sqlparcel.instance");
        if (ids.Length == 0)
            return [];

        // Ask Docker for the specific fields we need. Never load the environment or health check logs.
        const string format = """{{.Name}}|{{index .Config.Labels "io.sqlparcel.instance"}}|{{index .Config.Labels "io.sqlparcel.provider"}}|{{.State.Status}}|{{if .State.Health}}{{.State.Health.Status}}{{end}}|{{.Image}}|{{range .NetworkSettings.Ports}}{{range .}}{{.HostIp}}:{{.HostPort}}{{end}}{{end}}""";
        string[] arguments = ["container", "inspect", "--format", format, .. ids.Split('\n', StringSplitOptions.TrimEntries)];
        var rows = await Docker.RunAsync(arguments);
        var items = new List<InstanceStatus>();
        foreach (var row in rows.Split('\n', StringSplitOptions.TrimEntries))
        {
            var fields = row.Split('|');
            if (fields.Length != 7 || fields[0] != "/" + fields[1] || fields[2] is not ("postgres" or "sqlserver" or "mysql"))
                continue;

            items.Add(new InstanceStatus(fields[1], fields[2], fields[3],
                fields[4].Length == 0 ? null : fields[4], fields[5], fields[6].Length == 0 ? null : fields[6]));
        }
        items.Sort((a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
        return items;
    }
}
