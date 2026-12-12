using System.Text.RegularExpressions;

namespace SqlParcel;

internal static class DatabaseName
{
    // Use a portable subset of unquoted identifiers. PostgreSQL limits names to 63 bytes.
    public static void Validate(string name, string provider)
    {
        var reserved = provider switch
        {
            "sqlserver" => name.ToLowerInvariant() is "master" or "model" or "msdb" or "tempdb",
            "postgres" => name.ToLowerInvariant() is "postgres" or "template0" or "template1",
            "mysql" => name.ToLowerInvariant() is "mysql" or "sys" or "information_schema" or "performance_schema",
            _ => false
        };
        if (reserved || !Regex.IsMatch(name, @"\A[A-Za-z_][A-Za-z0-9_]{0,62}\z"))
            throw new ArgumentException("Use a non-system database name of up to 63 ASCII letters, digits or underscores, starting with a letter or underscore.");
    }
}
