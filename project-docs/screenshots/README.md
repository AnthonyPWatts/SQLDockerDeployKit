# Screenshot Pack

These images show the SQLDockerDeployKit experience across source code, the
command line, Docker Desktop, a database client, and GitHub Actions. The wide
overview is intended for portfolio cards, case-study headers, and social link
previews; the individual 16:9 images work as project screenshots or article
illustrations.

## Portfolio Overview

![SQLDockerDeployKit portfolio overview](../images/screenshots/00-portfolio-overview.png)

Suggested caption:

> SQLDockerDeployKit turns provider-specific SQL into repeatable SQL Server and
> PostgreSQL demo images, then proves the result with the same 5:5:5 Movies data
> contract locally and in CI.

## Individual Screenshots

### SQL Script Workspace

![SQL scripts in Visual Studio Code](../images/screenshots/01-sql-script-workspace.png)

Provider folders, bootstrap scripts, the shared smoke helper, and the SQL Server
seed data in a realistic editing session.

### CLI Usage

![Docker CLI workflow](../images/screenshots/02-cli-usage.png)

The PostgreSQL provider being pulled from GHCR, started locally, checked for
health, and queried with the included smoke SQL. The password is deliberately
masked.

### Images in Docker Desktop

![Provider images in Docker Desktop](../images/screenshots/03-docker-desktop.png)

The published SQL Server 2022 and PostgreSQL 16 providers shown together as
local images.

### MoviesDB Query Results

![MoviesDB SELECT query results](../images/screenshots/04-dbms-query-results.png)

A `SELECT *` against the SQL Server Movies table, using the repository's real
schema and seed rows.

### Provider Smoke Tests in CI

![Provider smoke tests in GitHub Actions](../images/screenshots/05-ci-provider-smoke-tests.png)

The three-provider build matrix with the PostgreSQL smoke-test step expanded.

## Accuracy and Reuse

The screenshots are staged documentation compositions, not current runtime test
evidence. They use the repository's real paths, commands, provider names,
schema, seed data, and `5:5:5` smoke contract. Volatile local details such as the
container ID and displayed image sizes are illustrative.

The GitHub Actions composition is based on successful workflow run
[#58](https://github.com/AnthonyPWatts/SQLDockerDeployKit/actions/runs/28133411202)
for commit `d7c05bf`; its job names, status, and timings were checked against the
run. The explanatory `5:5:5` line summarises the assertion performed by
`scripts/smoke-test-provider.sh` rather than reproducing a literal log line.

The displayed image IDs use the current published GHCR manifest config digests
at the time the pack was made. The source composition is retained in
[`source/gallery.html`](source/gallery.html) so text, framing, or portfolio
branding can be adjusted without editing the PNGs directly.

The project is public domain, so the screenshots can be copied to a portfolio,
case study, README, or article. No real password is shown and the staged
connection uses `localhost` only. The older
[`ads-connected-local.png`](../images/ads-connected-local.png) remains available
as the project's original database-client capture.

## File Guide

| File | Size | Best use |
| --- | --- | --- |
| `00-portfolio-overview.png` | 1920 × 1080 | Portfolio hero, case-study header, social preview |
| `01-sql-script-workspace.png` | 1600 × 900 | Source organisation, provider model |
| `02-cli-usage.png` | 1600 × 900 | Local developer workflow, quick-start article |
| `03-docker-desktop.png` | 1600 × 900 | Container packaging and multi-provider story |
| `04-dbms-query-results.png` | 1600 × 900 | End result, database demo, seeded data |
| `05-ci-provider-smoke-tests.png` | 1600 × 900 | CI/CD, verification, engineering case study |
