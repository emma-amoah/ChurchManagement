# Multi-tenant stage 1: one API, many churches

## How it works
- Every church is a row in `Tenants` (created in the back office). Every business table has a `TenantId`.
- **Reading and writing are scoped for you.** `AppDbContext` hides other churches' rows from every query and stamps the church on every new row. Services never filter by church themselves.
- **Which church a request is for**
  - Signed in: the `tid` claim inside the access token. A client cannot pick another church.
  - Not signed in (sign-in page, public branding): the `code` query string or the `X-Church-Code` header; with no code, the default church.
  - The platform account (`SuperAdmin`) has no church, so it sees no church data and uses `/api/v1/platform/*` only.
- **Accounts** belong to one church (`AspNetUsers.TenantId`). Accounts are not filtered automatically (sign-in has to find them), so `UserService` checks the church on every lookup.
- **Sign-in with a church code**: the account must belong to that church. A wrong code gives the same "Incorrect email or password" as a wrong password.
- **Branding, plan limits and subscription status** are per church (each church has its own profile row and its own plan).
- **Reports** (`usp_Get*` procedures) take a `@TenantId`.
- **Text messages** carry their church through the background queue.
- **New church from the back office**: optionally give the first administrator's email. They get an email with a link to choose their password. Starting data (giving types) is created automatically.

## After merging (in this order)
1. Pull `main`.
2. Create the migration from the solution folder:

       dotnet ef migrations add AddTenantId --project ChurchManagement.Api

   Check it: it should add a `TenantId` column to the business tables and to `AspNetUsers`, and swap the unique indexes for ones that start with `TenantId`. It must not drop tables.
3. Run the API (Development applies migrations and installs `sql/procedures/*.sql` on start). On start-up the API:
   - gives all existing rows and accounts to the default church (the church that existed before). It is safe to run again;
   - re-installs the report procedures with the new `@TenantId` parameter.
4. The app installs the files in `sql/procedures/` at every start-up (they are `CREATE OR ALTER`). If you turned that off with `Database__InstallProcedures=false`, run them yourself once, or the dashboard and reports fail with "too many arguments".
5. Check, signed in as the church admin: members, giving, the dashboard and reports look the same as before.
6. In the back office, create a second church with its admin email. Sign in as that admin (set `VITE_MULTI_TENANT=true` on the web app to see the church code field) and confirm it starts empty and cannot see the first church's data.

## Limits of stage 1 (honest list)
- **Email addresses are unique across all churches.** One account belongs to one church. The same person in two churches needs two emails.
- **`TenantId` is a real foreign key to `Tenants`** (every tenant table, and `AspNetUsers.TenantId` when it is not null). The database refuses a row for a church that does not exist. Before the migration that adds the keys, run `sql/maintenance/check-tenant-ids.sql`: every count must be 0.
- **No self-registration.** The public `POST /auth/register` endpoint was removed; church administrators create every user.
- **Uploads on disk:** member photos are kept per church in `{Storage:RootPath}/photos/{churchId}/`. Photos saved before this change stay in `photos/` and are still served (to the record that points at them); they move into a church folder only when replaced. Church logos live in the database.
- **Not compiled by the author** (no .NET SDK available). CI builds it. There are no automated tests for tenant isolation yet, which is the most valuable next addition.

## Automated tests

`ChurchManagement.Tests` checks the isolation promise against a real SQL Server (query filters, foreign keys and unique indexes behave differently in fake in-memory databases). Each run creates its own database, applies every migration to it (so a broken migration fails the tests), and drops it afterwards.

What is covered: a church sees only its own rows; no church selected means nothing is visible and nothing can be written; another church's record cannot be fetched by id; new rows (including status history) are stamped; a row cannot be saved to a church other than the one in use; the database rejects an unknown church; the church of an existing row cannot be changed; deleted rows are hidden but kept; the same name may exist in two churches but not twice in one.

Run them locally by pointing `TEST_SQL_CONNECTION` at a SQL Server where databases can be created, then `dotnet test`:

```powershell
$env:TEST_SQL_CONNECTION = "Server=localhost,1433;User Id=sa;Password=<your local sa password>;TrustServerCertificate=True"
dotnet test
```

Without that variable the database tests are reported as skipped. GitHub Actions starts a throwaway SQL Server container for them on every pull request.

## Sign-in sessions

Every request checks that the account is still active (`AccountStatus`, remembered for 30 seconds and forgotten at once when an administrator deactivates or activates the account). A deactivated person is therefore refused within seconds, not when their 15-minute access token runs out. Role changes still apply when the token is renewed (at most 15 minutes).

The API trusts the forwarded client address from whatever proxy is in front of it (right for Azure App Service, which cannot be reached any other way). If you put another proxy in front, such as Cloudflare or Front Door, revisit `ForwardedHeadersOptions` in `ServiceCollectionExtensions`.
