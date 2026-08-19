# Development

## Prerequisites

- .NET 8 SDK
- Node.js 20+ / npm 10+
- PostgreSQL 14+
- `ffmpeg` on `PATH` (`apt-get install ffmpeg` on Debian/Ubuntu) - required
  for the Reel Video Generator (Phase 12); see [AI.md](AI.md)'s "Reel Video
  Generator". Without it, reel generation fails per-asset with a sanitized
  error but nothing else is affected.
- `dotnet-ef` global tool: `dotnet tool install --global dotnet-ef`

## A note on this repo's current dev host

This project was built on a shared VPS that already had another,
unrelated project running on it, with PostgreSQL installed as a **native
systemd service** (not Docker) on the default port, and no Docker Engine
installed. Rather than install Docker system-wide on a shared host (a
heavier, less reversible change) or fight over ports with the existing
project, the setup here:

- Uses the **native** Postgres 14 service, with a **dedicated role and
  two databases** created just for this project (`realestateai_dev`,
  `realestateai_test`) — isolated from anything else on the box.
- Ships `docker-compose.yml` and `infrastructure/docker/*.Dockerfile` for
  environments where Docker *is* available/preferred (a clean dev laptop,
  CI, or a dedicated production host) — `infrastructure/scripts/start-dev.sh`
  auto-detects which mode applies and does the right thing either way.

If you're on a clean machine with Docker, `docker compose up -d postgres`
works as normal; the rest of this doc is identical either way. (An earlier
version of this project also ran Redis as a native service here, for a
planned Hangfire job queue that was never actually wired up - removed for
real in Phase 33 once confirmed genuinely unused; see docs/DEPLOYMENT.md's
"no Redis/Hangfire" note.)

## First-time setup

```bash
cp .env.example .env   # fill in real values; never commit .env

# Postgres role + databases (skip if using docker compose, which creates
# the DB for you via POSTGRES_DB/POSTGRES_USER/POSTGRES_PASSWORD)
sudo -u postgres psql -c "CREATE ROLE realestateai LOGIN PASSWORD 'change-me';"
sudo -u postgres psql -c "CREATE DATABASE realestateai_dev OWNER realestateai;"
sudo -u postgres psql -c "CREATE DATABASE realestateai_test OWNER realestateai;"

./infrastructure/scripts/start-dev.sh   # applies migrations to realestateai_dev
```

## Running the backend

```bash
cd backend/RealEstateAI.Api
dotnet run
# API:     http://localhost:5299
# Swagger: http://localhost:5299/swagger
# Health:  http://localhost:5299/health
```

The Marketing Job background worker (`MarketingJobWorker`) starts
automatically as part of this same process — there's no separate worker
process to run. It's an in-process queue (see [AI.md](AI.md)'s "Marketing
Job Engine"), so **restarting the API loses any `Queued`/`Processing` job**
— if you restart mid-development while a job is in flight, just click
"✨ Market This Property" again (or `POST` a new job) rather than expecting
the old one to resume. The SignalR hub is available at
`/hubs/marketing-jobs` (backend-complete; the frontend currently polls
instead of connecting to it — see AI.md).

## Running the frontend

```bash
cd frontend/real-estate-ai-web
npm install
npm start   # http://localhost:4200, proxies API calls per environment.development.ts
```

## Tests

```bash
# Backend — integration tests hit the real realestateai_test database
cd backend
dotnet test

# Frontend — headless Chrome via Karma
cd frontend/real-estate-ai-web
npm test
```

If `ng test` can't find Chrome, either install `chromium-browser` or set
`CHROME_BIN` to your Chrome/Chromium binary before running — see
`karma.conf.js`.

The backend suite got noticeably slower starting Phase 12 - "Market This
Property" tests now trigger real `ffmpeg` video encodes (one per
language), which take real wall-clock time even for a short reel. This is
genuine work, not a regression to chase away.

## Adding a migration

```bash
export PATH="$PATH:$HOME/.dotnet/tools"
cd backend
dotnet ef migrations add <DescriptiveName> \
  --project RealEstateAI.Infrastructure --startup-project RealEstateAI.Api
dotnet ef database update \
  --project RealEstateAI.Infrastructure --startup-project RealEstateAI.Api
```

## Angular CLI version note

The Angular CLI's latest major requires Node 22+. This repo targets
**Angular 19**, the latest version compatible with Node 20 LTS, since that's
what's available on the current dev host. Upgrade the CLI major version
alongside a Node upgrade, not independently.
