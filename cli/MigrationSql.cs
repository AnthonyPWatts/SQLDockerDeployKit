namespace SqlParcel;

internal sealed class MigrationSql(string provider)
{
    private bool SqlServer => provider == "sqlserver";
    private string Table => SqlServer ? "dbo.SqlParcelHistory" : "public.sqlparcel_history";

    public string History => SqlServer ? $"""
        SET NOCOUNT ON;
        IF OBJECT_ID(N'{Table}', 'U') IS NOT NULL
            SELECT CONCAT(version_id, '|', script_name, '|', checksum_sha256) FROM {Table} ORDER BY version_id;
        SELECT 'SQLPARCEL_END';
        GO
        """ : $"""
        SELECT to_regclass('{Table}') IS NOT NULL AS has_history
        \gset
        \if :has_history
        SELECT concat(version_id, '|', script_name, '|', checksum_sha256) FROM {Table} ORDER BY version_id;
        \endif
        SELECT 'SQLPARCEL_END';
        """;

    public string Step(IEnumerable<Migration> applied, Migration change, bool rollback)
    {
        // Only numeric IDs, validated file stems and hexadecimal digests enter the history statements.
        static string Values(Migration row) => $"({row.Version}, '{row.Name}', '{row.Checksum}')";
        var expected = applied.Select(Values).ToArray();
        var changed = $"(SELECT COUNT(*) FROM {Table}) <> {expected.Length}";
        if (expected.Length > 0)
            changed += $"""
                 OR EXISTS (
                    SELECT version_id, script_name, checksum_sha256 FROM {Table}
                    EXCEPT SELECT * FROM (VALUES {string.Join(", ", expected)}) AS expected(id, stem, digest)
                )
                """;

        var statement = rollback
            ? $"DELETE FROM {Table} WHERE version_id = {change.Version};"
            : $"INSERT INTO {Table} (version_id, script_name, checksum_sha256) VALUES {Values(change)};";
        var script = rollback ? change.Down : change.Up;
        const string columns = "version_id int PRIMARY KEY, script_name varchar(110) NOT NULL, checksum_sha256 varchar(64) NOT NULL";
        return SqlServer ? $"""
            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @lockResult int;
            EXEC @lockResult = sys.sp_getapplock @Resource = 'SqlParcelHistory',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @lockResult < 0 THROW 51000, 'Could not lock migration history', 1;
            IF OBJECT_ID(N'{Table}', 'U') IS NULL
                CREATE TABLE {Table} ({columns}, applied_utc datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
            GO
            IF {changed} THROW 51001, 'Migration history changed', 1;
            GO
            {script}
            GO
            {statement}
            COMMIT TRANSACTION;
            GO
            """ : $"""
            BEGIN;
            SET LOCAL lock_timeout = '15s';
            SELECT pg_advisory_xact_lock(hashtext('SqlParcelHistory'));
            CREATE TABLE IF NOT EXISTS {Table} ({columns}, applied_utc timestamptz NOT NULL DEFAULT now());
            DO $sqlparcel$
            BEGIN
                IF {changed} THEN RAISE EXCEPTION 'Migration history changed'; END IF;
            END
            $sqlparcel$;
            {script}
            ;
            {statement}
            COMMIT;
            """;
    }
}
