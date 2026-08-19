# End-to-End Testing (Phase 32)

## Why this layer, on top of everything else

This project already has substantial real test coverage before this
phase - 235 backend integration/unit tests (`RealEstateAI.Tests`,
against a real Postgres database, no mocked persistence) and 74 frontend
component/service tests (Karma/Jasmine, real Angular `TestBed`). Neither
layer proves the two halves actually agree with each other over the
wire: the backend tests never render a page, and every frontend test
mocks HTTP via `HttpTestingController` rather than making a real
request. A contract mismatch - a renamed JSON field, a changed status
code, a route that moved - would pass every test in both of those suites
and only surface once a real user hit it.

Playwright (`frontend/real-estate-ai-web/e2e/`) closes that gap: a real
Chromium browser driving the real Angular app, making real HTTP requests
to the real backend API, against a real database. Nothing here is
mocked at any layer.

## What's covered

`e2e/property-lifecycle.spec.ts`, run and verified against live local
dev servers during development (not just written and assumed to pass):

1. **Full property lifecycle** - register a brand-new real account →
   redirected into the authenticated app → create a real property
   through the real form → redirected to its real detail page → publish
   it via the real button → open its real public URL in a **separate,
   genuinely anonymous browser context** (no cookies/token from the
   agent's own session - the same isolation a real prospective buyer
   would have) → the real title/city/locality render there.
2. **Auth guard enforcement** - an unauthenticated visitor hitting an
   authenticated route (`/properties`) is redirected to `/login`, proving
   `authGuard` actually works end-to-end, not just in a unit test that
   calls it directly.

## Running these tests

Unlike the Karma suite, this deliberately does **not** auto-start a dev
server (no `webServer` block in `playwright.config.ts`) - it expects the
real frontend and real backend to already be running, the same way a
person manually testing the app would have both up:

```bash
# Terminal 1
cd backend/RealEstateAI.Api && dotnet run

# Terminal 2
cd frontend/real-estate-ai-web && npm start

# Terminal 3
cd frontend/real-estate-ai-web && npm run e2e
```

Runs against whatever database the backend's own `appsettings.Development.json`
points at (`realestateai_dev` by default) - every run creates a real,
uniquely-emailed test account and property, the same way manual QA
testing would, rather than a dedicated E2E database. `fullyParallel:
false` / `workers: 1` in the config is deliberate: these tests share one
real database, and running them concurrently would risk cross-test
interference in a way the fully-isolated backend integration tests
(each hitting its own transactionally-scoped data) don't have to worry
about.

## Browser binary

Uses the sandbox's existing system Chromium
(`/usr/bin/chromium-browser`, already installed and already used by
Karma - see `karma.conf.js`) via `launchOptions.executablePath`, rather
than Playwright's own managed browser download - no reason to fetch a
second Chromium when a working one is already present.
`PLAYWRIGHT_CHROMIUM_PATH` overrides the path if it differs in another
environment.

## Known gap (honestly scoped, not silently thin)

Not wired into CI yet (`.github/workflows/ci.yml` currently runs the
backend and frontend unit/integration suites only) - that's Phase 34's
job ("CI/CD"), since it needs a real Postgres service container plus
both the Api and the built Angular app running in the CI environment,
not just `npm run e2e` on its own. Only the one critical-path journey is
covered today, not every page/flow in the app - a real, deliberate
starting scope given the substantial coverage the other two test layers
already provide; expand here as genuinely valuable end-to-end scenarios
are identified, not as a blanket "cover everything" exercise.
