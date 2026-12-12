using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SqlParcel;

internal static class Azure
{
    private const string ImagePattern = @"\A([a-z0-9][a-z0-9.-]*(:[0-9]+)?/)?([a-z0-9][a-z0-9._-]*/)*[a-z0-9][a-z0-9._-]*(:[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}|@sha256:[a-f0-9]{64})\z";

    public static void Write(string image, string provider, string format, string output, string? container = null,
        string? database = null)
    {
        if (!Regex.IsMatch(image, ImagePattern, RegexOptions.NonBacktracking))
            throw new ArgumentException("Specify a public image with a tag or sha256 digest, without credentials or a URL scheme.");

        JsonObject document;
        if (format is "tfvars" or "terraform")
        {
            document = new JsonObject { ["database_image"] = image, ["database_provider"] = provider };
            if (database != null)
            {
                DatabaseName.Validate(database, provider);
                document["database_name"] = database;
            }
            if (format == "terraform")
            {
                ProjectFiles.CreateDirectory(output, staging =>
                {
                    foreach (var file in new[] { "main.tf", ".terraform.lock.hcl" })
                        ProjectFiles.Extract($"terraform/{file}", Path.Combine(staging, file));
                    WriteJson(Path.Combine(staging, "terraform.tfvars.json"), document);
                    File.WriteAllText(Path.Combine(staging, ".gitignore"),
                        ".terraform/\n*.tfstate\n*.tfstate.*\n*.tfplan\n*.tfvars\n*.tfvars.json\ncrash*.log\n");
                });
                Console.WriteLine($"Created a Terraform project in {Path.GetFullPath(output)}. Review the public endpoint before deploying.");
                return;
            }
        }
        else if (format == "arm")
        {
            if (database != null)
                throw new ArgumentException("--database is only used in Terraform connection outputs.");
            using var source = typeof(Azure).Assembly.GetManifestResourceStream("azure.json")
                ?? throw new InvalidOperationException("Missing ARM template.");
            document = JsonNode.Parse(source)!.AsObject();
            var parameters = document["parameters"]!;
            parameters["databaseImage"]!["defaultValue"] = image;
            parameters["databaseProvider"]!["defaultValue"] = provider;
            if (container != null)
                parameters["containerGroupName"]!["defaultValue"] = container;
        }
        else
        {
            throw new ArgumentException("Choose arm, tfvars or terraform.");
        }

        WriteJson(output, document);
    }

    private static void WriteJson(string output, JsonObject document)
    {
        using var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
        using var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true });
        document.WriteTo(writer);
    }

    public static async Task DeployAsync(string image, string provider, string mode, string subscription, string group, string container)
    {
        if (mode is not ("what-if" or "deploy"))
            throw new ArgumentException("Choose render, what-if or deploy.");
        // az is a batch launcher on Windows. Pass only restricted identifiers to it.
        if (!Guid.TryParseExact(subscription, "D", out var id) ||
            !Regex.IsMatch(group, @"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,89}\z") ||
            !Regex.IsMatch(container, @"\A[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\z"))
            throw new ArgumentException("Invalid subscription GUID, resource group or lower-case container group name.");

        var work = Directory.CreateTempSubdirectory("sqlparcel-azure-");
        try
        {
            Write(image, provider, "arm", Path.Combine(work.FullName, "template.json"), container);
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "az")
            {
                UseShellExecute = false,
                WorkingDirectory = work.FullName
            };
            if (OperatingSystem.IsWindows())
                foreach (string arg in new[] { "/d", "/c", "az" })
                    start.ArgumentList.Add(arg);

            foreach (string arg in new[] { "deployment", "group", mode == "deploy" ? "create" : "what-if",
                "--subscription", id.ToString(), "--resource-group", group, "--template-file", "template.json" })
                start.ArgumentList.Add(arg);

            // Inherit the terminal so Azure CLI can prompt for the missing secure parameter.
            Console.WriteLine($"Azure {mode} for {group}/{container}. The database port is public.");
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Azure CLI.");
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Azure CLI exited with code {process.ExitCode}.");
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }
}
