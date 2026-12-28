# Overseer Church Management System: project handoff

Single shared reference for both Kwasi and AI coding agents working on Overseer. Keep this file focused on **durable facts, rules, and decisions** — do not track open PR tables or temporary CI states here (GitHub is the source of truth for PRs).

Anything marked **(verify)** has not been confirmed against the live Azure, Cloudflare, Paystack, BMS, or email systems.

---

## 1. Who and what

- **Owner:** Emmanuel Kwasi Amoah ("Kwasi"). Level 300/400 BSc Information Technology student at GCTU (Accra, Ghana). Backend-focused (ASP.NET Core, EF Core, SQL Server). Also runs freelance photography as "Claz Photography".
- **Product:** **Overseer**, a multi-tenant church management SaaS sold to churches in Ghana. One system, many churches, each church's data strictly isolated.
- **Origin:** Started as a single-church API for Kwasi's attachment project at Pandora Software Consulting (PSC), built to Francis's security and implementation standards (same as the TaskFlow API training project). Now a multi-tenant SaaS with a back office, plans, self sign-up, and online SMS top-ups.
- **Business status:** Not yet a registered business. Paystack is on a Starter (unregistered) account. Legal pages are live (`CMS.WEB/src/legal/business.ts`).

---

## 2. How we work together (read this)

- **PR-driven flow:** AI opens small, focused PRs; CI runs; Kwasi reviews and merges. He is often away from his PC, so EF migrations are created and pushed inside the PR.
- **Split by area** (to avoid clashes on shared files like `index.css` or `package.json`):
  - **API & EF migrations → Antigravity** (has .NET 10 SDK locally to compile, run non-DB tests, and verify migrations before pushing).
  - **Web UI & visual checks → Claude** (tests in a real browser against mocked APIs).
  - **Cross-stack features:** open and merge the **API PR first**, then build the web PR against the merged contract.
  - **Web build plumbing / Dependabot:** one agent at a time so `package.json` / `package-lock.json` never collide.
- **Cross-review both ways:** whoever did **not** write a PR reviews it — especially for roles, multi-tenancy, payments, HTML sanitising, and migrations.
- **Review surrounding code, not just the diff.** A diff alone cannot catch a missing tenant filter, an unsafe `IgnoreQueryFilters()`, or a skipped permission check. Check the surrounding services, controllers, and call sites.
- **Ask when unsure.** Ask instead of guessing on anything that changes the product. Do not repeat mistakes from TaskFlow.
- **Complete, ready-to-use code**, not fragments.
- **Plain, short reports:** say what changed, what Kwasi has to do, and what is untested. No recap of steps.
- **Mocked tests are not live tests:** always state what was only tested against mocks or without a real database/provider.
- **Update this doc** when architecture, pricing, roles, or key decisions change — not for routine PRs.

### Environment notes
- **Claude Code:** No .NET compiler in the sandbox (CI is the only C# check). `gh pr create` and GraphQL are blocked; use REST `gh api`.
- **Antigravity:** Has .NET 10 SDK (`10.0.115`) and .NET 8 (`8.0.134`), Node 22, `git`, `gh`, Docker, and a built-in browser agent. SQL Server DB tests still run in CI (unless Docker SQL Server is configured).

---

## 3. Repositories, stack, and deploy

| | API | Web |
|---|---|---|
| GitHub | `emma-amoah/ChurchManagement` | `emma-amoah/CMS.WEB` |
| Stack | ASP.NET Core on .NET 10, EF Core, SQL Server | Vite 8, React 18, TypeScript 5.9, TipTap 3, Dexie 4, Tauri 2 scaffold |
| Hosting | Azure App Service (`overseercms`, deploys on push to `main`) | Cloudflare Workers (`wrangler.jsonc`, `overseer-web`, deploys on push to `main`) |
| CI | `.github/workflows/dotnet.yml` (.NET 10 + SQL Server 2022 service container; restore, build, vulnerable-package warning, `dotnet test`) | `.github/workflows/ci.yml` (Node 24; `npm ci`, `typecheck`, `build` incl. `scripts/check-csp.mjs`) |
| Deploy gap | `.github/workflows/main_overseercms.yml` builds & deploys Release **without running tests or a `/health` check** | `.github/workflows/deploy-cloudflare.yml` requires `VITE_API_URL` secret (`https://...`) and reads `VITE_MULTI_TENANT` repo var |
| Related docs | `docs/HANDOFF.md`, `docs/MULTI-TENANT.md`, `docs/PLATFORM.md`, `docs/ACTIVITY-LOG.md`, `docs/DEPLOYMENT.md` | `README.md`, `NOTES-TAURI.md` |

**Web build flag:** `VITE_MULTI_TENANT=true` must be set in the web build (`VITE_MULTI_TENANT` repo var) to show the church-code box on sign-in and the "Start your free trial" link. `/signup` and `/verify-email` always exist.

**Environment variables / secrets (never commit):**
- API: `Jwt__*`, `Email__*` (Brevo), `Storage__*`, `Seed__SuperAdminEmail` / `Seed__SuperAdminPassword` (see `docs/PLATFORM.md`), `Cors:AllowedOrigins`
- SMS: `Sms__Enabled`, `Sms__ApiKey`, `Sms__SenderId` (BMS / mNotify API)
- Push: `Push__*` (Web Push VAPID keys; **verify live in Azure**)
- Paystack: `Paystack__SecretKey` (`sk_test_...` until live), `Paystack__CallbackUrl` (Messages page URL)
- Web CI: `VITE_API_URL` (secret), `VITE_MULTI_TENANT` (var), `CLOUDFLARE_API_TOKEN`, `CLOUDFLARE_ACCOUNT_ID`

---

## 4. Architecture rules that matter

- **Multi-tenancy** (see also `docs/MULTI-TENANT.md`):
  - Every church is a `Tenant`. Rows belonging to a church implement `ITenantOwned` (`TenantId`).
  - `AppDbContext` applies a global query filter (current church only, soft-deleted hidden), stamps `TenantId` on new rows, and forbids changing it. `ApplyQueryFilters` adds a `TenantId` index and `Restrict` FK to `Tenants`.
  - **`AspNetUsers.TenantId` is not filtered automatically** (sign-in must find accounts across churches), so `UserService` must check the church on every lookup.
  - Platform and background jobs (no church selected) must set `TenantId` explicitly and use `IgnoreQueryFilters()` for reads.
  - Reports (`usp_Get*` stored procedures) take `@TenantId`.
- **Entities:** Most inherit `BaseEntity` (Guid v7 id, audit fields, soft delete, `RowVersion` for optimistic concurrency).
- **EF migrations:** Keep `<timestamp>_<Name>.cs`, `<timestamp>_<Name>.Designer.cs`, and `AppDbContextModelSnapshot.cs` in sync, preserving each file's UTF-8 BOM state. CI DB tests run `MigrateAsync()` and fail on pending model changes.
- **Errors:** `BadRequestException` (400), `NotFoundException` (404), `ConflictException` (409), `PlanLimitException` (402) from `Helpers/`. The web UI displays messages directly, so write messages for end users.
- **Subscription guard:** Expired (after 7-day grace), suspended, cancelled, or unverified churches are read-only (writes return 402 except `/api/v1/auth/*`; reads and sign-in keep working).
- **Background workers / hosted services:**
  - `DatabaseInitializer` (migrations and seeding)
  - `ActivityLogWriter`
  - `PushDispatcher`
  - `SmsDispatcher`
  - `UnverifiedChurchCleanupWorker`
  - `TrialReminderWorker`
- **API V1 controllers:** `Activity`, `Announcements`, `Auth`, `ChurchDetails`, `ChurchProfile`, `Events`, `Gatherings`, `GiftClaims`, `Giving`, `Households`, `Members`, `Ministries`, `MyProfile`, `Notifications`, `PastorNotes`, `PaystackWebhook`, `Plan`, `Platform`, `Push`, `Reports`, `Roles`, `Signup`, `Sms`, `Users`.

---

## 5. Roles and permissions

- **Permission catalogue** (`Models/Permissions.cs`, 18 fixed keys): `members.view`, `members.edit`, `members.admin`, `members.lookup`, `households.manage`, `attendance.manage`, `events.manage`, `announcements.manage`, `ministries.manage`, `giving.manage`, `giving.reopen`, `reports.view`, `reports.attendance`, `sms.send`, `users.manage`, `roles.manage`, `church.profile`, `pastornotes.use`.
- **Five built-in system roles per church** (`Models/Roles.cs`): `Admin`, `Pastor`, `Treasurer`, `Secretary`, `Member`.
  - Abilities are editable, but system roles cannot be renamed or deleted.
  - `Admin` holds everything except `pastornotes.use` (private to pastors) and must always keep `users.manage` and `roles.manage`.
  - `Pastor` gets people, church life, reports, `church.profile`, and `pastornotes.use`.
  - `Treasurer` gets `members.lookup`, `giving.manage`, `reports.view`. (Web Treasurer desk tab is restricted to the Treasurer.)
  - `Secretary` gets `members.view`, `members.edit`, `members.lookup`, `households.manage`, `attendance.manage`, `events.manage`, `announcements.manage`, `ministries.manage`, `reports.attendance`, `sms.send` (no money, no accounts, no private notes).
  - **Custom roles** require `Plan.AllowCustomRoles` (**Standard** or **Premium**; Starter keeps the 5 built-in roles only). Custom roles map to Identity role `Member`.
- **Tokens & enforcement:** JWT carries `perm` claims plus a `pv` marker (older tokens without `pv` fall back to role defaults). Controllers use `[RequirePermission(a, b)]` (any of). Web uses `can(...)` / `P.<ability>`.
- **PIN:** Quick-unlock PIN is compulsory when `PinRules.MustSetPin` is true.
- **Role-grant security rule:** Users with `users.manage` must not grant a role stronger than their own (only an Admin can grant Admin; others can only grant abilities they hold themselves).

---

## 6. Church code and sign-in

- Sign-in uses email + password; **church code is required for staff** (`PinRules.MustSetPin`) and optional for ordinary members. Web prefills the church code when known.
- Unverified churches are refused sign-in after a valid password, with a resend-confirmation option.

---

## 7. Self sign-up, free trial, and church details

- Self sign-up at `/signup`: church name (suggests code, live availability check), church type, applicant role (`General Overseer / Head Pastor`, `Branch Pastor`, `Church Administrator`, `Secretary`, `Finance Officer`), admin name, email, **required Ghana phone**, password, authority confirmation (`AuthorityConfirmedAt`), terms checkbox.
- Status starts `TenantStatus.Unverified` until email confirmation (1-hour Identity token; resend supported).
- Confirming email starts a **30-day free trial** (`SignupRules.TrialDays = 30`) on hidden inactive plan `trial` (`MaxUsers = 5`, `AllowCustomRoles = true`, `MonthlySmsLimit = 20`, `IsActive = false`, `SortOrder = 0`).
- **Trial reminders (`TrialReminderWorker`):** Emails churches **7 days** and **2 days** before trial end (tracked via `TrialRemindersSent`; skips missed earlier reminders if downtime occurred).
- **Cleanup (`UnverifiedChurchCleanupWorker`):** Daily job removes unconfirmed churches older than **7 days** (`UnconfirmedKeepDays = 7`) if they have no confirmed account, members, or recorded payments.
- **Church details & member IDs:** Location, date founded, and configurable `MemberIdPrefix` / membership numbers.
- **Branches:** Deliberately not built. One church = one tenant.

---

## 8. Texting (SMS) and online top-up (Paystack)

- Provider: BMS (mNotify API) using Kwasi's account; default sender `Sms__SenderId`; custom sender ID gated by `AllowCustomSenderId` (Premium).
- Allowance order: plan `MonthlySmsLimit` first, then prepaid wallet (`Tenant.SmsCredits`, `SmsCreditEntry`). Failed parts refund only what came from the wallet. Low-credit warning fires at ≤100 credits.
- **Online top-up (Paystack redirect):**
  - Endpoints: `GET /sms/packs`, `POST /sms/purchases`, `POST /sms/purchases/{reference}/verify`, `POST /paystack/webhook` (HMAC-SHA512 `x-paystack-signature` over raw body).
  - Credit added once only on verified Paystack success, exact pesewa amount, GHS currency (`pay:<reference>` unique index + concurrency guard).
  - Off in UI until `Paystack__SecretKey` is set.
  - Placeholder packs in `Services/Sms/SmsPacks.cs`: **500** for GH₵25 (`2_500`), **1,000** for GH₵50 (`5_000`), **2,000** for GH₵95 (`9_500`), **5,000** for GH₵225 (`22_500`).
  - Confirm BMS per-text cost before finalizing prices (previous estimate: ~GH₵0.0249/text monthly, ~GH₵0.0227/text quarterly).
  - Paystack support (merchant 2132760) confirmed prepaid SMS credits are allowed; **full keys are needed to receive payments**.

---

## 9. Plans and pricing

Seeded once by `PlatformSeeder.Lineup()` (after seeding, the back office owns edits). One-off rename from `basic` (sort order 11) to `standard` lives in `PlatformSeeder.SeedPlansAsync`; old hidden plan is `legacy-basic`.

| Plan | Code | Price / month | Members | Staff accounts | Texts / month | Extras |
|---|---|---|---|---|---|---|
| Starter | `starter` | **GH₵150** intro for 6 paid months (`IntroPrice`/`IntroMonths`), then **GH₵200** ("After your free first month") | 150 | 4 | 200 | 5 built-in roles only |
| Standard | `standard` | **GH₵350** | 600 | 12 | 600 | Custom roles (`AllowCustomRoles`) |
| Premium | `premium` | **GH₵699** | 2,000 | 40 | 1,500 | Custom roles, custom church name & logo, custom SMS sender ID |

- **Staff-only account limit:** `MaxUsers` counts staff accounts only; plain `Member` accounts are free.
- **Intro pricing fields:** `Plan.IntroPrice`, `Plan.IntroMonths`; back office displays next payment price and remaining intro months.
- **Plan change requests & usage:** Churches can view plan usage and submit plan change requests; back office can approve requests and delete unused plans. Sign-up and plan pages suggest a plan by church size.
- **Default church:** Original church stays on Premium (or most complete plan if deleted) with no end date.
- **Not built yet:** Online payment for the plan subscription itself (currently recorded manually via `TenantPayment` in the back office).

---

## 10. Paying for the plan: next major feature (not built)

User-initiated mobile money push renewal via Paystack **Charge API** (`mobile_money` with `phone`, `provider`: `mtn | vod | atl` — **AirtelTigo is `atl`, not `tgo`**).
- Flow: ending-soon banner → Plans page → Pay GH₵X → pick network + phone → `pay_offline` (~180s PIN prompt) → poll verify endpoint + confirm via `charge.success` webhook (same idempotent HMAC-SHA512 pattern as SMS top-up).
- Test whether Telecel (`vod`) needs a voucher/OTP step.
- MoMo authorisations are not reusable (user-initiated only; no silent auto-renewal).
- Edge cases: early renewal extends from current period end (not today); keep 7-day read-only grace period; consider sharing endpoint with SMS packs via `metadata.type`.
- **Paystack Starter limit:** Unregistered Ghana businesses can collect up to **GH₵30,000 total** (plan renewals + SMS credit combined) before payments pause pending business registration.

---

## 11. Web, offline, desktop/mobile, and legal

- **Legal pages:** Terms of Service, Privacy Policy, and Refund Policy live (including successor-business transfer clause); details live in `CMS.WEB/src/legal/business.ts`. Policy defaults still need Kwasi's confirmation.
- **Offline-first first slice:** `CMS.WEB/src/offline/` (`db.ts`, `SyncContext.tsx`, `sync.ts`) — PWA shell caching + Dexie outbox for **members only**.
- **Tauri 2 shell scaffold:** `CMS.WEB/src-tauri/` (`com.overseercms.app`, desktop/Android/iOS icons, CSP matched to `public/_headers`). No Tauri-specific features yet; requires native SDKs to build (see `NOTES-TAURI.md`).
- **Rich-text notes:** Pastor/sermon notes use TipTap 3 (`CMS.WEB/src/notes/`). Always sanitise stored note HTML before displaying or printing.
- **Existing modules summary:** Members & households (photos, CSV import, membership numbers), attendance (gatherings), events & calendar, announcements, ministries & special groups, giving (batches, types, records, gift claims, treasurer desk, bank/MoMo statement import), reports (giving & attendance), pastor notes (private via `pastornotes.use`), notifications (bell + Web Push), activity log, Bible page, church profile & branding, light/dark/church themes, platform back office (`SuperAdmin`).

---

## 12. Live items Kwasi still has to do / verify

1. Confirm `Paystack__SecretKey` and `Paystack__CallbackUrl` in Azure + Paystack webhook URL `https://<api>/api/v1/paystack/webhook`, then run a live **test payment** **(verify)**.
2. Set/verify `Push__*` (VAPID keys) in Azure and test Web Push on a real phone **(verify)**.
3. Verify `VITE_MULTI_TENANT=true` is set in GitHub Actions repo vars for `CMS.WEB` **(verify)**.
4. Live-check roles (including Secretary), sign-up → email confirm → 30-day trial → reminder emails, plan change requests, and offline member outbox **(verify)**.
5. Register the business, upgrade/activate Paystack, then switch to live keys.
6. Confirm legal policy defaults (refund terms, etc.).
7. Get written confirmation from Francis about code ownership.
8. Confirm real per-text cost with BMS before finalizing SMS pack prices.

---

## 13. Open risks and known gaps

- Web UIs tested mostly against mocked APIs; live end-to-end checks are still needed.
- Web Push untested on a real phone **(verify)**.
- Azure deploy workflow (`main_overseercms.yml`) deploys without running tests or a `/health` check.
- SMS monthly-quota check is not atomic (two simultaneous broadcasts can overshoot slightly).
- Trial end / read-only expiry behaviour relies on existing logic — verify live.
- Trial plan is hidden/inactive (back office cannot pick it manually).
- Email confirmation link lasts 1 hour (global Data Protection lifespan also affects password-reset tokens).
- `Permissions.cs` comment still mentions "four roles" though `Roles.All` now has five (cosmetic).
- Offline Dexie outbox currently covers **members only**.
- Tauri `src-tauri/` is a scaffold only; not yet built on desktop/Android/iOS.

---

## 14. Backlog

1. **Pay for the plan with MoMo push** (section 10), after business registration and live Paystack keys.
2. **Safer deploys:** run tests + `/health` check before Azure deploy in `main_overseercms.yml`.
3. **Group `@tiptap/*` updates** in Dependabot config so split PRs stop failing `npm ci`.
4. **Extend offline cache + outbox** beyond members (Households, Attendance, Giving).
5. **Yearly member giving statements.**
6. **Remove unused church profile/logo endpoints.**
7. **Azure cost trim.**
8. **NKJV Bible via API.Bible.**
9. **Branch support** (design first).
10. **Real SMS pack pricing** after BMS cost check.
11. **Tauri desktop/mobile builds** once native SDKs are available.

---

## 15. Key decisions log

- Five built-in editable system roles (`Admin`, `Pastor`, `Treasurer`, `Secretary`, `Member`); custom roles gated to **Standard** and **Premium**.
- Self sign-up: **30-day free trial** with 20 free texts and 7-day / 2-day email reminders; staff must supply church code; applicant confirms authority and Ghana phone.
- Plans: **Starter** (GH₵150 intro × 6 paid months, then GH₵200), **Standard** (GH₵350), **Premium** (GH₵699). Staff accounts only count toward `MaxUsers`; plain Member accounts are free.
- Unconfirmed churches deleted after 7 days (safe against confirmed accounts, members, and recorded payments).
- Branches deferred.
- Paystack Starter account acceptable until approaching GH₵30,000 total collections.
- Offline-first + Tauri 2 chosen as the path toward desktop/mobile from one codebase.
- Terms include successor-business transfer clause.
- **Dual-agent workflow:** API/migrations → Antigravity, Web UI/visual checks → Claude, cross-review both ways with full surrounding context, single handoff file in `docs/HANDOFF.md`.

---

## 16. How to resume in a new conversation

Point the agent to `docs/HANDOFF.md` in `emma-amoah/ChurchManagement` and ask it to check GitHub for current open PRs and CI status before starting.
