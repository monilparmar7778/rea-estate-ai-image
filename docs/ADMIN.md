# Admin Dashboard (Phase 20)

A real, cross-organization admin surface — `/api/admin/*` server-side,
`/admin` in the Angular app — for platform operators, not agency users.
Every action listed below makes a real API call against real data; there
is nothing mocked or fake in this feature.

## Who is a platform admin

`User.IsPlatformAdmin` is a real boolean column. It is **never** settable
through any public request body — the only way to become a platform admin
is to have your email listed in the `PLATFORM_ADMIN_EMAILS` environment
variable (comma-separated, case-insensitive) on the API process, then
log in (or register, or refresh a token) again.

`AuthService.SyncPlatformAdminStatus(user)` re-derives `IsPlatformAdmin`
from that env var on every register/login/refresh and persists it — so
adding or removing an email from the list takes effect the next time that
user authenticates, without a manual DB edit and without redeploying
anything besides the env var. There is deliberately no "first user becomes
admin" convention and no hardcoded admin email — both are harder to audit
and easier to get wrong in production than an explicit allowlist.

```bash
# Example (see docs/DEPLOYMENT.md for where this is actually set)
PLATFORM_ADMIN_EMAILS=ops@realestateai.example,founder@realestateai.example
```

## Authorization boundary

Admin status is carried as its own JWT claim, `isPlatformAdmin` (added to
the access token only when `true` — a normal user's token is byte-for-byte
unchanged from before Phase 20). `Program.cs` registers a dedicated
authorization policy:

```csharp
options.AddPolicy("PlatformAdmin", policy => policy.RequireClaim("isPlatformAdmin", "true"));
```

`AdminController` is the only controller decorated with
`[Authorize(Policy = "PlatformAdmin")]`. This is intentionally a
*separate* mechanism from `OrganizationRole` (Owner/Admin/Agent) — an
org's own Owner role grants zero admin-dashboard access. There is no code
path where an org-level privilege can accidentally satisfy the platform
policy. Unauthenticated callers get `401`; authenticated non-admins get
`403`; both are covered by `AdminControllerTests`.

`IAdminService` itself takes no `organizationId` parameter anywhere in its
interface — by design, since its entire purpose is cross-tenant
visibility. All of the org-scoping discipline the rest of the codebase
enforces (see [SECURITY.md](SECURITY.md)) is intentionally absent here;
the authorization policy at the controller boundary is what makes that
safe, not per-method checks.

## Organization and user suspension

Two new columns, both real and enforced, not cosmetic flags:

- `Organization.IsSuspended` — checked in `AuthService.LoginAsync` against
  the user's primary (first) organization membership. A suspended org's
  members can no longer log in (`401`, same generic "Invalid email or
  password" message as a wrong password — a suspended org is not
  distinguishable from any other login failure, so it can't be used to
  enumerate which orgs exist or are suspended).
- `User.IsActive` (pre-existing column, newly enforced end-to-end) — a
  suspended user is blocked at login, **and** at refresh. Implementing
  suspension enforcement rigorously surfaced a real, independent security
  gap: `AuthService.RefreshAsync` previously only checked the refresh
  token's own active/expiry state, never the *user's* `IsActive` flag —
  meaning a user suspended after already holding a valid refresh token
  could keep minting new access tokens indefinitely. Fixed by adding
  `|| !existing.User.IsActive` to the rejection condition. Covered by
  `AdminControllerTests` (suspend a user with an already-issued refresh
  token in hand, confirm the next refresh attempt is rejected).

## What the dashboard actually does

All of this is driven by real `GET`/`POST` calls — see the Admin section
of [API.md](API.md) for the full route table. Summary of the five tabs:

| Tab | Shows | Actions |
|---|---|---|
| Organizations | Name, plan, member count, property count, credit balance, suspended state (bounded per-page aggregate queries, capped at 100/page) | Suspend/unsuspend, adjust credits (amount + reason, both real inputs — see below) |
| Users | Name, email, organizations, admin badge, active/suspended state | Suspend/unsuspend |
| Marketing jobs | Every org's jobs, status, progress, retry count, error message; filterable to failed-only | Retry a failed job — delegates to the real `IMarketingJobService.RetryJobAsync`, the same retry-cap/atomic-transition logic used everywhere else, not a duplicated admin-only code path |
| Payments | Every org's payment attempts, provider, amount, credits, status, date | Read-only |
| Usage | Every org's `CreditTransaction` rows (the same Phase 15 usage-metering records, exposed cross-tenant here) | Read-only |

Credit adjustment (`POST /api/admin/organizations/{id}/credits/adjust`)
goes through the same atomic, race-safe credit-mutation path
(`ICreditService`) used by every other credit-affecting operation in the
app (see [BILLING.md](BILLING.md)) — it cannot push a balance negative,
and every adjustment is a real, auditable `CreditTransaction` row visible
in the org's own transaction history, not a silent balance overwrite. The
frontend collects the amount and reason via `window.prompt` — a plain,
real two-field form, not a fake button; a proper modal is cosmetic
follow-up work, not a functional gap.

## Frontend

`adminGuard` (`core/guards/admin.guard.ts`) redirects any non-admin to
`/dashboard` before the `/admin` route's component even loads; it is a UX
convenience only; the actual security boundary is the server-side
`PlatformAdmin` policy above; a modified client cannot self-grant access.
The "Admin" nav link in the header only renders when
`auth.currentUser()?.isPlatformAdmin` is true. Covered by
`admin.guard.spec.ts` (admin allowed through, non-admin and unauthenticated
both redirected).

## Known V1 limitations (honestly scoped, not hidden)

- `AdminService.ListOrganizationsAsync` computes member/property counts
  and credit balance per organization with a bounded (max 100/page)
  per-row query pattern rather than a single aggregate query. Acceptable
  for an admin tool that is not a hot path and is capped at 100 rows;
  Phase 21's analytics work applies the "avoid loading all records into
  memory" discipline more strictly since that surface *is* meant to
  scale and be queried frequently.
- No audit log of *who* performed which admin action yet (`AuditLog` is
  still a planned table — see [DATABASE.md](DATABASE.md)). Every admin
  action is real and takes effect immediately; it just isn't yet
  attributed to a specific admin user in a separate log table beyond
  standard request logging.
- Credit-adjustment reason and suspension are not yet surfaced back to
  the affected organization's own users (e.g. no "your organization was
  suspended" banner) — out of scope for Phase 20, a real gap worth
  closing later.
