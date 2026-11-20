# OVERSEER platform: back office, plans and subscriptions

## What it adds
- `SuperAdmin` role and `/api/v1/platform/*` endpoints (summary, plans, churches, payments, suspend, reactivate, cancel).
- `GET /api/v1/entitlements`: what the signed-in church's plan allows, its usage and status.
- Plan limits (custom branding, text messaging, member and user counts) answer HTTP 402.
- A church whose subscription ended (7-day grace), or that is suspended or cancelled, becomes read-only: writes answer 402, reading and sign-in keep working.
- The platform account is hidden from each church's user list.

## After merging
1. Add to `ChurchManagement.Api/.env` (git-ignored, never commit):

       Seed__SuperAdminEmail=you@example.com
       Seed__SuperAdminPassword=<a long password of your own, 10+ characters>

   Use a different email from the church admin's.
2. Create the migration (Package Manager Console, default project `ChurchManagement.Api`):

       Add-Migration AddPlatform
       Update-Database

   It should only create `Plans`, `Tenants` and `TenantPayments`.
3. Run the API. It seeds the Basic and Premium plans, a default church on Premium with no end date (nothing changes for the existing church) and the super admin account.

## Limits of this stage
- Churches are recorded with plan and billing, but do not yet have separate data or users. That needs a `TenantId` on every table (next stage). Until then the plan rules apply to the single church marked `IsDefault`.
- Payments are recorded by hand. No online payment is connected.
- This code was written without a .NET compiler available: build it and run the tests before merging.
