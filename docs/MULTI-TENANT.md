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
- **No foreign key from `TenantId` to `Tenants`** yet (existing rows are assigned after the migration). Add it as a later migration.
- **Self-registration** (`POST /auth/register`) joins the church of the request (its code, or the default church).
- **Uploads on disk** (member photos) are not yet separated per church. File names are random ids, so they cannot be guessed, but they share one folder.
- **Not compiled by the author** (no .NET SDK available). CI builds it. There are no automated tests for tenant isolation yet, which is the most valuable next addition.
