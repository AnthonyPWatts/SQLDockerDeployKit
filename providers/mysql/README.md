# MySQL 8.4 for local development

Use Docker in Linux container mode and put the SQLParcel executable on your path.
For your own MySQL scripts, skip `init`, replace the sample path and use
`--database inventory` to change the default database name.

```powershell
$env:MYSQL_ROOT_PASSWORD = 'Sp1!' + [guid]::NewGuid().ToString('N')
sqlparcel init ./movie-scripts-mysql --provider mysql
sqlparcel build ./movie-scripts-mysql --provider mysql --tag movies:mysql
sqlparcel start movies:mysql --name movies-mysql --port 0
```

Connect as `root` to `moviesdb` on the printed loopback port. You can also
use the client inside the container. Enter the runtime password when prompted.

```powershell
docker exec -it movies-mysql mysql -u root -p moviesdb
```

Use `sqlparcel reset movies-mysql` for fresh data, then
`sqlparcel remove movies-mysql` to discard the instance and anonymous volume.
To test the same image directly with Docker, run these commands from the repository root in Bash.

```bash
docker build -f providers/mysql/Dockerfile -t movies:mysql .
bash scripts/smoke-test-provider.sh mysql movies:mysql
```

## Initialisation

The [official entrypoint](https://github.com/docker-library/mysql/blob/master/8.4/docker-entrypoint.sh)
creates `MYSQL_DATABASE` and runs each SQL file through the native client
when the data volume is empty. Keep each procedure and its
[DELIMITER directives](https://dev.mysql.com/doc/refman/8.4/en/mysql-commands.html)
in the same file. Readiness requires an authenticated TCP query on port 3306
after the temporary socket-only server has stopped. The root password is
supplied at runtime. Keep it private and use disposable credentials.

Use `sqlparcel apply ./changes --instance movies-mysql --database moviesdb`
to preview ordered changes. Add `--execute` to run them with the built-in
client. Use SQL Server or PostgreSQL for transactional migrations, host
client commands, snapshots and Azure.

## Distribution

SQLParcel supplies the build instructions and example SQL. Docker pulls the
[MySQL 8.4 image](https://github.com/docker-library/docs/blob/master/mysql/README.md).
The SQLParcel workflows do not publish a MySQL image. Before redistributing
one, review the [MySQL licence and corresponding source requirements](https://github.com/mysql/mysql-server/blob/8.4/LICENSE)
and the licences of other packages included in the selected base image.
