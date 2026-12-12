using System.Diagnostics;

namespace SqlParcel;

internal static class Docker
{
    public static Task<string> RunAsync(params string[] arguments) => RunAsync(CancellationToken.None, arguments);

    public static Task<string> RunAsync(CancellationToken cancellationToken, params string[] arguments) =>
        InvokeAsync(cancellationToken, arguments);

    public static Task<string> CreateVerifierAsync(string image, string variable) =>
        InvokeAsync(CancellationToken.None, ["create", "--pull", "never", "--env", variable, image], variable);

    private static async Task<string> InvokeAsync(CancellationToken cancellationToken, string[] arguments,
        string? temporaryPasswordVariable = null)
    {
        var start = new ProcessStartInfo("docker")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        if (temporaryPasswordVariable != null)
            start.Environment[temporaryPasswordVariable] = "Sp1!" + Guid.NewGuid().ToString("N");
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Docker.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"docker {arguments[0]} failed. {(await stderr).Trim()}");

        return (await stdout).Trim();
    }
}
