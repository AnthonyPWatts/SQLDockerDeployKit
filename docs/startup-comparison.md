# Script startup and native restores

Keep script startup as the default for both providers. In this run, packaging
a SQL Server backup or a PostgreSQL dump took longer, made the image larger
and offered no measurable startup advantage. The fixture is deliberately
simple. A database with expensive transformations or a much larger dataset
could give different results.

## Measurements

One local run per path on Docker Desktop 29.10.1 with Linux x86-64 containers,
SQL Server 2022 and PostgreSQL 16. The base images were already present.
Times include Docker client overhead. The readiness poll sleeps for 250 ms
between queries, so small timing differences are inconclusive.

| Engine | Source | Build (s) | Docker image bytes | First successful query (s) |
| --- | --- | ---: | ---: | ---: |
| SQL Server | SQL scripts | 0.931 | 2,192,024,269 | 5.835 |
| SQL Server | Native backup | 9.189 | 2,230,460,797 | 6.952 |
| PostgreSQL | SQL scripts | 1.449 | 661,116,827 | 2.280 |
| PostgreSQL | Custom dump | 5.925 | 661,839,606 | 2.281 |

Every run returned five movies, five actors, five links, 100,000 synthetic
rows and one payload index. The SHA-256 of the ordered fixture rows matched
across the four runs.

```text
9a3da848e18c1ccefb7b9a59681de06a32a0503f0f9017921e9aee694df4bd9b
```

## Reproduce locally

Run from the repository root with Docker, Bash, OpenSSL and GNU coreutils.

```sh
bash scripts/benchmark-startup.sh sqlserver
bash scripts/benchmark-startup.sh postgres
```

The script builds without layer reuse, adds a table of 128-character synthetic
payloads to MoviesDB and measures from `docker run` until a query confirms
the counts and index. Image size comes from `docker image inspect` and can
differ from registry transfer size.

The native build includes the script build and first startup, export,
verification, copy, seed-container removal and a second image build.
The separate row digest comparison is excluded from timing. SQL Server uses
`BACKUP DATABASE` with checksums and `RESTORE VERIFYONLY`. PostgreSQL uses a
custom-format `pg_dump` and checks its archive directory with `pg_restore --list`.
The final check for both is a full restore into a fresh container followed by
the same queries and digest comparison.

The experiment copies only the database backup or dump from the seed
container. It never captures a container filesystem or mounted data volume.
Passwords are generated per container at runtime. Only use public synthetic
data here. The local Docker build cache can retain layers after the temporary
tags are removed. The release workflow excludes these experiments.
