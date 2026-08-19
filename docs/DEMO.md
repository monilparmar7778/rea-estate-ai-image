# Demo Mode

Phase 37. A real, one-command way to populate a ready-to-show demo
organization - for a sales walkthrough, an investor demo, or just trying
the product without manually creating everything by hand.

## What it is (and isn't)

This is **not** a separate "demo mode" UI flag or a mock dataset baked
into the frontend. It's a seeder (`DemoDataSeeder`, in
`RealEstateAI.Infrastructure/Seeding/`) that drives the exact same real
application services (`IAuthService`, `IPropertyService`,
`ISubscriptionService`) a real user's browser calls through the real API -
so the seeded organization is exactly as valid as one created by hand
through the real UI: a real hashed password, a real Free-plan
subscription (immediately upgraded to Agency via the same real,
no-payment-needed `ChangePlanAsync` a real "Upgrade" button calls - the
Free plan's real, backend-enforced 1-property limit, see
[BILLING.md](BILLING.md), would otherwise block seeding more than one
listing), real slugs, real database rows.

No property photos are seeded. Generating placeholder images and
presenting them as real listing photos would cross the "no fake output"
line this whole project holds elsewhere - every demo property instead
relies on the app's own real, already-built gradient fallback (Phase
9/10's poster/carousel generators) when there's no cover photo.

## Running it

```bash
cd backend/RealEstateAI.Api
dotnet run -- seed-demo
```

A dedicated CLI verb, not a server mode - it seeds and exits immediately,
never starting Kestrel, and is never triggered automatically by any HTTP
request or normal `dotnet run` (with no arguments) startup. Requires the
same `ConnectionStrings:DefaultConnection` any other run needs (see
`.env.example`); applies pending EF Core migrations itself first, so it
works standalone against a brand-new database.

**Idempotent** - safe to run more than once. If the demo user already
exists, it's reused (not duplicated); if the demo organization already
has properties, seeding is skipped entirely.

Against the real Docker stack (Phase 33 - see [DEPLOYMENT.md](DEPLOYMENT.md)),
run it inside a fresh `api` container connected to the same compose
network, so it can reach the real `postgres` service by its real
Compose-DNS hostname:

```bash
docker compose run --rm api seed-demo
```

## What it creates

One organization ("Ahmedabad Property Solutions (Demo)") with:

| | |
|---|---|
| Login | `demo@realestateai.local` / `DemoPass123` |
| Plan | Agency (unlimited properties, upgraded from the Free-plan default) |
| Properties | 6 - a 3 BHK apartment, a villa, a 2 BHK rental, a residential plot, a commercial shop, and a 5 BHK independent house, all in real Ahmedabad localities (Satellite, Bopal, Prahladnagar, Vastrapur, SG Highway, Thaltej) |
| Published | 4 of the 6 - the other 2 are left as drafts, so the demo shows both the internal dashboard's draft/published states and the real public `/property/{slug}` page for the published ones |

The demo login credential is intentionally fixed and documented here in
plain text - it's synthetic, non-sensitive seed data by design, not a
real customer account. Only run `seed-demo` against a database you're
comfortable seeding this into (a dedicated demo/staging deployment, or
your own local dev database) - never point it at a real customer's
production database.

## What it doesn't do

- Doesn't generate AI marketing content (descriptions, posters,
  carousels, reels) for the seeded properties - that costs real credits
  and API calls even against the Mock provider's simulated cost, and a
  demo walkthrough of "✨ Market This Property" is more convincing live,
  generated in front of the person you're demoing to, than pre-baked.
- Doesn't seed an admin user - see [ADMIN.md](ADMIN.md) for how to grant
  platform-admin access via `PLATFORM_ADMIN_EMAILS` if you also want to
  demo the admin dashboard.
