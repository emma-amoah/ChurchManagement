# Activity log (back office troubleshooting)

The platform administrator (SuperAdmin) can see what every church has been doing over the last **7 days**, to find out
what went wrong when a church reports a problem.

## What is recorded
| Category | Examples | Level |
|---|---|---|
| Request | every change (POST/PUT/PATCH/DELETE), every failed request (4xx/5xx), slow reads | Info / Warning (4xx) / Error (5xx) |
| Auth | signed in, wrong password, unknown email, locked account, deactivated account, wrong church code, password changes | Info / Warning |
| Data | "Created Member", "Updated Member (Phone, Email)", "Deleted Household", with record ids | Info |
| User | account created, role changed, activated or deactivated | Info |

Each request line has the church, the person, route, status, duration, IP, browser and a **trace id**. For 5xx errors the line
also holds the exception (type, message and stack). Lines of one request share the trace id, and the trace id is the
**Support code** a user sees on an error screen, so paste it into the search to find exactly that failure.

**Never recorded:** request bodies, query strings, passwords, tokens, or field values (only the *names* of changed fields).

## Endpoints (SuperAdmin only)
- `GET /api/v1/platform/activity` filters: `tenantId`, `userId`, `level`, `category`, `traceId`, `search`, `from`, `to`, `page`, `pageSize`
- `GET /api/v1/platform/activity/summary?tenantId=` totals, errors, failed sign-ins, per-day counts, and the endpoints failing most
- `GET /api/v1/platform/activity/{id}` one line with its details and the other lines of the same request

## Settings (`ActivityLog` section, all optional)
| Key | Default | |
|---|---|---|
| `Enabled` | `true` | turn the whole log off |
| `RetentionDays` | `7` | older lines are deleted hourly |
| `LogReads` | `false` | `true` keeps every GET, not just slow or failed ones |
| `SlowRequestMs` | `1500` | a read slower than this is kept |

## How it works
Lines go into an in-memory queue and a background service saves them in batches, so logging never slows or breaks a request.
If more than 5000 lines wait (database down), new ones are dropped. Lines still queued when the app stops are lost.

## Setup
```
dotnet ef migrations add AddActivityLog --project ChurchManagement.Api
```
Check the migration only creates `ActivityLogs` (if you have not yet generated `AddTenantId`, generate that first).
