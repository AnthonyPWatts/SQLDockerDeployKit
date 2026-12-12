# Changing an existing database

Use `apply` for one-off scripts and `migrate` for a versioned sequence. Use
`reset` only to discard an entire managed instance and start fresh.

## Write a reversible change

Create a dedicated directory. Use a positive, unique 3–9 digit prefix,
an underscore and a short ASCII name. Both directions are required. SQLParcel
uses numeric order and accepts gaps. Keep migrations separate from the files
you pass to `build` or `apply`, which would otherwise execute both directions.

`migrations/001_stock.up.sql`

```sql
CREATE TABLE stock (sku int PRIMARY KEY, units int NOT NULL);
```

`migrations/001_stock.down.sql`

```sql
DROP TABLE stock;
```

This reversal discards stock data. Test the down script and back up anything
that must survive. A rollback runs your SQL and cannot recover data by itself.

## Preview and execute

For a running SQL Server or PostgreSQL instance created by SQLParcel,
run the built-in client without publishing a port. For example, to change
the `inventory` database in `orders`, run the following in PowerShell.

```powershell
$target = @('--instance', 'orders', '--database', 'inventory')
& $parcel migrate ./migrations @target
& $parcel migrate ./migrations @target --execute
& $parcel rollback ./migrations @target
& $parcel rollback ./migrations @target --execute
```

The client runs as the administrator inside the container. Keep each
script self-contained. Previewing either operation reads database history.

For a separate server, install the provider client (`psql` or `sqlcmd`) on PATH. Use a development
database and a dedicated account. The database must already exist. The
following PowerShell example assumes `$parcel` points to the executable and
`PGPASSWORD` is supplied by your environment.

```powershell
$target = @('--provider', 'postgres', '--server', 'localhost', '--database', 'inventory', '--user', 'developer')
& $parcel migrate ./migrations @target
& $parcel migrate ./migrations @target --execute
& $parcel rollback ./migrations @target
& $parcel rollback ./migrations @target --execute
```

The preview connects and reads history without creating a table. Add
`--execute` to apply pending versions in order or revert **one** latest
version. Repeating `migrate` skips recorded changes. For SQL Server, select
`--provider sqlserver` and supply `SQLCMDPASSWORD` or use `--integrated`
without `--user`. Use `--port` for non-default ports.

## Reproduce a particular version

Use `--to` with the numeric prefix of a migration to choose where to stop.
For a database at version 1 with migrations `001`, `003` and `010`, the
first preview below includes versions 3 and 10. After applying them, the
rollback preview includes just the down script for version 10.

```powershell
& $parcel migrate ./migrations @target --to 010
& $parcel migrate ./migrations @target --to 010 --execute
& $parcel rollback ./migrations @target --to 003
```

The target is the last version to keep. To preview reverting every applied
change, use `rollback --to 0` with your directory and target. Review every
down script before adding `--execute`. A missing version or a target in the
wrong direction stops the run before any changes. Requesting the current
version performs no work.

## History and transaction boundaries

SQLParcel stores the version, name, SHA-256 checksum and time in
`dbo.SqlParcelHistory` or `public.sqlparcel_history`. The checksum covers
the name and both directions with normalised line endings. Keep the original
files for every applied version. A missing, inserted, changed or reordered
version in recorded history stops the run. Add a new pair to correct a mistake.

Each change runs in its own transaction with a database lock and another
history check. The SQL and history update commit together. Earlier successful
versions remain applied if a later one fails. Verify the reported version
and database state before retrying an interrupted command.

Use reviewed UTF-8 SQL that can run inside a transaction. SQL Server batches
can use `GO`. Avoid explicit transaction control, database switches, client
directives, concurrent index builds and operations that require a separate
connection. SQLParcel rejects common mistakes but does not parse every
dialect or sandbox scripts. A native client can execute commands on the host.
Run trusted migrations only.
