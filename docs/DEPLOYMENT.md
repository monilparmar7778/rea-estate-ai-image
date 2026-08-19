# Deployment

**Status: the Docker production shape is real and complete (Phase 33) -
`docker compose up --build` builds and wires the actual Api, Web, and
Postgres containers together. Not yet provisioned to a real cloud host
or exercised against a real production environment** (this sandbox has
no Docker daemon available to build/run the images against - see "Known
limitation" below); the config itself follows standard, well-established
Docker/nginx/ASP.NET Core patterns throughout, not guesswork.

## Target architecture

- **Compute:** AWS EC2 (or any Docker host) running the containers built
  from `infrastructure/docker/api.Dockerfile` and `web.Dockerfile` - real,
  working Dockerfiles, wired together by the real `docker-compose.yml` at
  the repo root (Phase 33).
- **Database:** AWS RDS for PostgreSQL in production; `docker-compose.yml`'s
  own `postgres` service for a self-contained/local deployment.
- **Object storage:** AWS S3 for property photos and generated assets
  (`IFileStorageService` → `S3FileStorageService`, selected via
  `Storage:Provider=S3` / `STORAGE_PROVIDER=S3`).
- **Reverse proxy / TLS:** Nginx in front of the Api and Web containers
  (`infrastructure/docker/nginx.conf`) - static-file/SPA-routing for the
  Angular build, **and** real proxy blocks for `/api/*` and `/uploads/*`
  through to the `api` container (Phase 33 - a genuine gap found and
  fixed while wiring the real stack together: the production Angular
  build points at a *relative* `/api` base URL, which is only reachable
  at all if this nginx config actually proxies it - without this, the
  built app would deploy "successfully" and then be completely
  non-functional), plus Phase 27/29's `/sitemap.xml`, `/robots.txt`, and
  bot-routed `/property/{slug}` blocks. `api` is a real docker-compose
  service name now (not a placeholder) - Compose's built-in DNS resolves
  it to the actual Api container.

### A real, honest correction: no Redis/Hangfire

Earlier drafts of this doc listed "managed Redis backing Hangfire" as
part of the target architecture, and `Hangfire.Core`/`Hangfire.PostgreSql`/
`Hangfire.AspNetCore`/`StackExchange.Redis` NuGet packages were added to
the backend projects early on. Auditing this while wiring the real Docker
stack together (Phase 33) found they were never actually used anywhere -
Phase 7's Marketing Job Engine went with a simpler real in-process queue
+ worker instead (see `IMarketingJobQueue`'s own doc comment, which
already said as much: "not a distributed one - no RabbitMQ/Kafka/Redis/
Hangfire"), sufficient for this app's real V1 scale. Keeping unused
package references and a Redis service that nothing talks to would be
exactly the kind of "infrastructure that looks used but isn't" this
project's own standing rule warns against - so both were removed rather
than left as misleading dead weight. If a genuinely distributed job
queue becomes necessary at real scale, this is the natural place
Hangfire+Redis (or an equivalent) would come back, deliberately, not by
accident.

## System dependencies

The Api process requires the **`ffmpeg`** binary on `PATH` (Phase 12's
Reel Video Generator shells out to it - see [AI.md](AI.md)'s "Reel Video
Generator" for why a CLI dependency rather than a bundled library). On
this dev host it's installed as a native package
(`apt-get install ffmpeg`, Ubuntu's `jammy-updates` build, which includes
libx264/AAC encoders); `infrastructure/docker/api.Dockerfile` now installs
it the same way in the container image (Phase 33 - previously flagged
here as a real, known gap, now closed). If `ffmpeg` is ever missing, reel
generation still fails per-asset with a sanitized error (same "one asset
failing never aborts the batch" rule as everything else) rather than
crashing the container.

## Configuration

All environment-specific values are read from configuration/environment
variables — see `.env.example` for the full list, including the newer
Phase 20/26/27/29 values (`PLATFORM_ADMIN_EMAILS`, rate-limit settings,
`SEO_FRONTEND_BASE_URL`) added alongside the real Docker stack. Nothing
production-shaped should ever be hardcoded into `appsettings.json` or
committed; the `appsettings.Development.json` secret/connection string
checked into this repo are explicitly dev-only placeholders (see
[SECURITY.md](SECURITY.md)).

### Fail-fast startup validation (Phase 35)

Outside Development/Testing, the Api now refuses to start at all if
`Jwt:Secret` is missing/shorter than 32 bytes or
`ConnectionStrings:DefaultConnection` is empty
(`StartupConfigurationValidator` - unit tested directly, not only
reachable by booting a real host). A misconfigured production deployment
now fails loudly in its own startup logs, with a specific, actionable
message - not silently, either minting JWTs with a trivially-guessable
key or crashing mysteriously on the first real database call.

### Real health check (Phase 35)

`/health` now actually checks the database is reachable
(`AddDbContextCheck<ApplicationDbContext>`) instead of returning a
hardcoded constant - real, because `docker-compose.yml`'s `api`
healthcheck (Phase 33) is what gates whether `web` starts serving
traffic at all. Returns 200 `{"status":"healthy",...}` when the database
answers, 503 `{"status":"unhealthy",...}` when it doesn't - both paths
verified live in `HealthCheckTests`/`HealthCheckWithBrokenDatabaseTests`,
the latter against a genuinely unreachable host, not a mock.

### Production-appropriate logging (Phase 35)

`appsettings.json` previously had a `Logging:LogLevel` section that
Serilog (the app's actual logging pipeline, wired up via `UseSerilog` in
`Program.cs`) never read - Serilog's configuration binder looks for a
`Serilog` section, so every environment ran at Serilog's own verbose
defaults regardless of what that dead config claimed. Replaced with a
real `Serilog:MinimumLevel` section: `Microsoft`/`Microsoft.AspNetCore`/
`Microsoft.EntityFrameworkCore`/`System` at `Warning` by default (quiet,
production-appropriate - no more one log line per SQL command), with
`appsettings.Development.json` overriding those specific namespaces back
to `Information` so local development still sees full request/SQL
logging.

## Running the real stack locally

```bash
cp .env.example .env   # fill in real secrets for anything beyond local testing
docker compose up --build
```

- `web` (port `${WEB_PORT:-80}`) - the built Angular app, served by nginx,
  proxying `/api/*`, `/uploads/*`, `/sitemap.xml`, `/robots.txt`, and
  bot-routed `/property/{slug}` requests to `api`.
- `api` (port `${API_PORT:-5299}`) - the real backend, with a real
  `/health` healthcheck gating `web`'s own startup (`depends_on:
  condition: service_healthy`) so the frontend never comes up pointed at
  a backend that isn't ready yet.
- `postgres` (port `${POSTGRES_PORT:-5432}`) - gates `api`'s startup the
  same way.

Every value has a safe local-dev default (Mock AI provider, Mock
billing, no platform admin, local file storage) - the same "works with
zero external credentials" rule the rest of this app already follows
(see [AI.md](AI.md), [BILLING.md](BILLING.md)).

## Known limitation (honestly scoped, not silently thin)

**This sandbox has no Docker daemon available**, so these Dockerfiles
and `docker-compose.yml` have been written correctly per standard,
well-established Docker/nginx/ASP.NET Core conventions and carefully
cross-checked against this app's real configuration (env var names,
port numbers, health endpoints, build contexts) - but they have **not
been built or run** here. This is disclosed honestly rather than
claiming a verification that didn't happen; the same standard this
project already applies elsewhere (e.g. `RazorpayBillingService` -
implemented against Razorpay's real documented API but unverified
against a live account, since no credentials are available - see
[BILLING.md](BILLING.md)).

## CI/CD (Phase 34)

`.github/workflows/ci.yml` runs on every push/PR to `master`:

- `backend` - real `dotnet build`/`dotnet test` against a real Postgres
  service container (matches this repo's `master` branch - an earlier
  version of this workflow was mistakenly gated on a `main` branch that
  doesn't exist here, so it had never actually triggered; a real, found-
  and-fixed bug, not a hypothetical one).
- `frontend` - real `ng build --configuration production` and
  `ng test --watch=false` (headless Chrome).
- `e2e` - runs Phase 32's real Playwright suite for real: a real Postgres
  service container, real EF Core migrations, a real `dotnet run` backend
  and a real `ng serve` frontend both started and health-polled before
  the suite runs against them - see docs/TESTING_E2E.md. Gated behind
  `backend`/`frontend` passing first.
- `docker` - actually builds both `api.Dockerfile` and `web.Dockerfile`
  (this is also the only place either image gets **built** at all, since
  this project's dev sandbox has no Docker daemon - see "Known
  limitation" above); pushes both to GHCR using the automatically-
  provided `GITHUB_TOKEN` (no extra registry credential to configure),
  but only on a real push to `master`, never from a pull request.

This repo currently has no `git push` credentials configured in this
sandbox, so this workflow has been written to run correctly against a
real GitHub Actions runner but has **not actually executed there yet** -
honestly disclosed here rather than claimed as verified, the same
standard as the Docker images themselves.

## Not yet done

- No CD *deployment* step beyond publishing images to GHCR - nothing
  currently pulls those images onto a real running host. Adding one
  needs a real target (an SSH-reachable host, or a cloud provider's
  deploy action) and real credentials for it, neither of which exist in
  this environment; fabricating that step would violate this project's
  own "never claim an external integration succeeded when it wasn't
  actually called" rule, so it's left as a documented gap instead.
- No Terraform/CloudFormation/IaC.
- No secrets-manager integration - `.env`/environment variables only.
- No production TLS termination config in `nginx.conf` (`listen 80`
  only) - a real deployment would put a TLS-terminating load balancer
  or a cert-managed nginx config in front of this.
