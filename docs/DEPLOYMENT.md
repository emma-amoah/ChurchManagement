# Deploying to Azure App Service

Two Web Apps: the API (`overseercms`, deployed by `.github/workflows/main_overseercms.yml`) and the site
(`overseercmsweb`, deployed by the workflow in the CMS.WEB repo). Both deploy on every push to `main`.

## 1. API settings (Azure portal → overseercms → Settings → Environment variables)

Nothing secret is stored in the repository. Add these as **App settings** (use `__` for nested names, exactly as in `.env.example`):

| Name | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__DefaultConnection` | the Azure SQL connection string (or add it under *Connection strings* with type *SQLAzure*) |
| `Jwt__Issuer`, `Jwt__Audience` | any fixed text, e.g. `overseer` |
| `Jwt__SigningKey` | a long random value (32+ characters). Changing it signs everyone out |
| `Cors__AllowedOrigins__0` | the site's address, e.g. `https://overseercmsweb.azurewebsites.net` (no trailing slash) |
| `Email__Provider` | `Brevo` (the default `File` only writes emails to a folder) |
| `Email__FrontendBaseUrl` | the same site address; used in password-reset links |
| `Brevo__ApiKey`, `Brevo__SenderEmail`, `Brevo__SenderName` | from Brevo (the sender must be verified there) |
| `Sms__Enabled`, `Sms__ApiKey`, `Sms__SenderId` | from mNotify (leave SMS off with `Sms__Enabled=false` until you have them) |
| `Seed__SuperAdminEmail`, `Seed__SuperAdminPassword`, `Seed__SuperAdminFullName` | the first platform administrator. Create it, sign in, change the password |
| `Storage__RootPath` | `/home/uploads`. On App Service Linux, `/home` is kept between deployments; the app folder is replaced |
| `Database__ApplyMigrations` | `true` (see step 2) |

Optional: `ActivityLog__RetentionDays` (default 7), `RateLimiting__AuthPermitPerMinute` (default 10).
Also turn on **Always on** (General settings) so the SMS queue and the activity-log writer keep running.

## 2. Database
- First deploy: with `Database__ApplyMigrations=true` the app applies pending migrations at start-up.
  Once you prefer to control it, set it to `false` and run `dotnet ef database update` yourself.
- Reports use stored procedures. The app installs `sql/procedures/*.sql` at every start-up (they are `CREATE OR ALTER`, so repeating is safe),
  which needs a database login allowed to create procedures (the Azure SQL admin login can). If the login may not,
  set `Database__InstallProcedures=false` and run those files yourself once per release.
  If the install fails the app still starts, and the log says which reports are affected.
- Every model change needs a migration committed first (`dotnet ef migrations add <Name> --project ChurchManagement.Api`).
  Deploying code that expects a table the database does not have makes those endpoints fail.

## 3. Check it works
- `https://<api>/health/live` answers `Healthy` (the app is up). `https://<api>/health` also checks the database.
- Sign in to the site as the super administrator; Overview should load.
- Send yourself a password-reset email to confirm Brevo and `Email__FrontendBaseUrl`.

## 4. Behind the proxy
The API trusts `X-Forwarded-For` / `X-Forwarded-Proto` from Azure's front end. That gives the correct client address to the sign-in
rate limit (10 attempts a minute per address) and to the activity log, and stops HTTPS redirection from looping.

## 5. Not covered here
Backups (turn on Azure SQL automatic backups and back up `/home/uploads`), custom domain and certificate, alerts on `/health`,
and a staging slot.
