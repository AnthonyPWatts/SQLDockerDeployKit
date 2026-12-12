# SQLParcel preview

Create a disposable database from an ordered directory of trusted SQL files.
The standalone executable includes the .NET runtime. Docker with Linux
containers is required for local databases. Run `sqlparcel --help` to see
the other commands.

## Try PostgreSQL

In PowerShell, run these commands from the extracted directory.

```powershell
$parcel = './sqlparcel.exe'
& $parcel --version
& $parcel init ./movie-scripts --provider postgres
& $parcel build ./movie-scripts --provider postgres --tag movies:preview
$env:POSTGRES_PASSWORD = [guid]::NewGuid().ToString('N')
& $parcel start movies:preview --name movie-demo --port 0
& $parcel list
docker exec movie-demo psql -U postgres -d moviesdb -c 'SELECT COUNT(*) FROM movies'
```

On Linux or macOS, use Bash and OpenSSL.

```bash
./sqlparcel --version
./sqlparcel init ./movie-scripts --provider postgres
./sqlparcel build ./movie-scripts --provider postgres --tag movies:preview
export POSTGRES_PASSWORD="$(openssl rand -hex 24)"
./sqlparcel start movies:preview --name movie-demo --port 0
./sqlparcel list
docker exec movie-demo psql -U postgres -d moviesdb -c 'SELECT COUNT(*) FROM movies'
```

The query should return a count of five. Use the printed loopback port
to connect as `postgres`. Omit `--port 0` to keep the database private.
Use fresh names and tags if you have run the example before.

**Reset and remove discard the selected database and its anonymous volume.**
Use `sqlparcel reset movie-demo` to replay the image, or
`sqlparcel remove movie-demo` to discard the instance. The image remains
available locally. Keep private data and passwords out of scripts and images.

## Other workflows

[SQLParcel documentation](https://github.com/AnthonyPWatts/SQLParcel#readme)
covers SQL Server, local MySQL, named databases, snapshots, migrations,
Azure templates and installation as a local .NET tool.

SQLParcel is released into the public domain. The standalone archives include
the runtime's licence and third-party notices. See the [.NET distribution
terms](https://github.com/dotnet/core/blob/main/license-information.md)
and [Windows-specific information](https://github.com/dotnet/core/blob/main/license-information-windows.md).
Database images are obtained separately and have their own terms.
