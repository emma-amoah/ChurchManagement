# Overseer platform: back office, plans and subscriptions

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
- Separate data and users per church arrive in multi-tenant stage 1: see `docs/MULTI-TENANT.md`.
- Payments are recorded by hand. No online payment is connected.
- This code was written without a .NET compiler available: build it and run the tests before merging.

## Text messages for many churches

You own one mNotify account (`Sms__ApiKey`). Every church sends through it, so churches never need their own provider account.

- **Default sender.** `Sms__SenderId` (for example `OVERSEER`) is the shared default. Churches on a plan without its own sender ID always send as the default.
- **Own sender ID is a plan feature.** Turn on "Own text-message sender ID" on a plan (Premium by default on a fresh install). Existing databases keep every plan at off until you edit it in the Plans page.
- **Platform admin sets it.** On a church's page, "Text messages" > "Set sender ID" stores the name (3 to 11 letters and digits, unique across churches). The plan must include the feature.
- **Approval.** Register the name with mNotify first. Tick "Approved" only once mNotify has approved it. Until then the church keeps sending as the default sender, so nothing breaks while you wait.
- **Monthly quota.** Each plan has "Text messages a month" (empty = no limit). A long message counts as several texts (160 characters each, 153 when joined; 70/67 for non-Latin text). Failed texts are not counted. A broadcast that would go over the limit is refused with a clear message, and the Messages page shows the remaining count.
- **Known limit.** The quota check is not atomic, so two broadcasts sent at the same moment could overshoot slightly.
- **History.** Each broadcast records the sender that was actually used.
