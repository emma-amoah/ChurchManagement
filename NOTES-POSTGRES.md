# Postgres (Neon) copy — what changed, what's untested

This branch/copy swaps the API from SQL Server to PostgreSQL (target: Neon). It was written and reviewed
by reading the code — **there is no .NET compiler or Postgres instance in the environment that wrote this**,
so none of it has actually been built, migrated, or run. Treat it as a reviewed draft, not a tested one.

## What was changed

- **Provider:** `Microsoft.EntityFrameworkCore.SqlServer` → `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.3
  (`ChurchManagement.Api.csproj`, `ServiceCollectionExtensions.AddPersistence`), with `EnableRetryOnFailure()`
  for Neon's cold starts.
- **Concurrency tokens (`RowVersion`):** SQL Server's `rowversion` column type updates itself on every write;
  Postgres has no equivalent column type. Every `.IsRowVersion()` became `.IsConcurrencyToken()`, and
  `AppDbContext` now sets `RowVersion = Guid.NewGuid().ToByteArray()` on every insert/update itself
  (`BumpRowVersions()`, called from `ApplyAuditRules`). The wire format (base64 `byte[]`) is unchanged, so
  `ConcurrencyExtensions`, every DTO, and the web app need **no changes** for this.
- **Stored procedures removed.** The 6 T-SQL procedures under `sql/procedures/` (dashboard stats, attendance
  summary, giving summary, giving by day, monthly trends, purge expired refresh tokens) don't move between
  providers. `ReportService` was rewritten as plain LINQ against the EF model instead — more round trips,
  but portable and testable (the original migration plan recommended this too). **Not measured against real
  data volumes**; the monthly-trends rewrite in particular loads a church's full membership-status history
  into memory rather than doing it as one set-based query. `ProcedureInstaller` and `sql/procedures/*.sql`
  were deleted; `DatabaseInitializer` no longer calls it.
- **Raw SQL rewritten for Postgres syntax:** `TenantProvisioner.AdoptUnassignedDataAsync` (`[brackets]` →
  `"quotes"`, SQL Server's `UPDATE ... FROM ... JOIN` → a plain `NOT EXISTS` subquery). `sql/maintenance/check-tenant-ids.sql`
  is a manual DBA script (not run by code) and was **not** converted — it's still T-SQL.
- **`HasFilter()` index filters:** `[IsDeleted] = 0` style fragments (17 of them, across 6 config files) →
  `"IsDeleted" = false` Postgres syntax.
- **Column types:** `varbinary(max)` → `bytea` (church logos); `decimal(18,2)` → `numeric(18,2)` (giving
  amounts — `decimal` is a valid Postgres alias so this one would likely have worked either way, changed
  for clarity).
- **Exception mapping:** `GlobalExceptionHandler` caught SQL Server error 2601/2627 for a unique-constraint
  409; now catches `Npgsql.PostgresException { SqlState: "23505" }` (Postgres's unique_violation code).
- **Tests:** `SqlServerFixture` → `PostgresFixture` (renamed in all 16 test files that use it), rewritten to
  spin up/tear down a Postgres database instead of a SQL Server one. Env var renamed
  `TEST_SQL_CONNECTION` → `TEST_PGSQL_CONNECTION`. CI (`.github/workflows/dotnet.yml`) now runs a
  `postgres:17` service container instead of `mssql/server`.
- **Removed `main_overseercms.yml`** (the Azure auto-deploy-on-push-to-main workflow) from this branch —
  it deploys straight to the live production Azure Web App and has no reason to exist on an experimental
  copy. If this ever becomes real, that workflow needs to be rebuilt deliberately against wherever this
  actually deploys, not restored as-is.

## What was NOT done (the real gap)

- **No migration was generated.** The old SQL-Server migrations were deleted (their `Up()`/`Down()` methods
  hard-code SQL Server column-type strings and cannot run against Npgsql — migrations don't move between
  providers). `ChurchManagement.Api/Migrations/README.md` has the one command needed:
  `dotnet ef migrations add InitialPostgresCreate`, run locally against a real/local Postgres. This is a
  five-minute, tool-generated, low-risk step — hand-authoring 15+ migrations' worth of DDL blind, with no
  compiler to check it, is not something worth attempting by hand, and is exactly the kind of mistake EF's
  own tooling exists to avoid.
- **205 existing tests are untouched beyond the fixture rename** — whether they pass against Postgres is
  unknown until `dotnet test` runs in CI.
- **Case sensitivity / collation**: Postgres string comparisons are case-sensitive by default; SQL Server's
  default collation is not. Nothing here was audited for places that implicitly relied on case-insensitive
  matching (e.g. email or church-code lookups) — worth a deliberate check, not assumed safe.
- **`sql/maintenance/check-tenant-ids.sql`** is still T-SQL; harmless (nobody runs it automatically) but
  needs rewriting if it's ever needed again here.

## To actually try this out

1. Create a Neon project (or run Postgres locally via Docker) and get a connection string.
2. `dotnet ef migrations add InitialPostgresCreate --project ChurchManagement.Api`, then
   `dotnet ef database update`.
3. `dotnet test` — expect some failures; this is the point of trying it before touching production.
4. Only after that is green does it make sense to think about cutting the real Overseer API over, and even
   then: on a paid Neon tier, not the free one (see the reliability notes already shared — free tier's
   backup/PITR retention is 6 hours, which is a downgrade from what a production SaaS needs).
