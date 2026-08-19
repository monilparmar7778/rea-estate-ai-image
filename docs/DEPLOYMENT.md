# Deployment

**Status: not yet implemented / not yet exercised.** This document
describes the intended target architecture so infrastructure work stays
aligned with it; nothing here has been provisioned or tested yet.

## Target architecture

- **Compute:** AWS EC2 (or any Docker host) running the containers built
  from `infrastructure/docker/api.Dockerfile` and `web.Dockerfile`.
- **Database:** AWS RDS for PostgreSQL.
- **Object storage:** AWS S3 for property photos and generated assets
  (`IFileStorageService` → `S3FileStorageService`, selected via
  `Storage:Provider=S3` / `STORAGE_PROVIDER=S3`).
- **Cache / background jobs:** managed Redis (e.g. ElastiCache) backing
  Hangfire.
- **Reverse proxy / TLS:** Nginx in front of the Api and Web containers
  (see `infrastructure/docker/nginx.conf` for the static-file/SPA-routing
  half, plus Phase 27's `/sitemap.xml` and `/robots.txt` proxy blocks -
  the only two paths currently proxied through to the Api; the rest of
  the Api-facing proxy config is not yet written). Those two blocks
  proxy to a placeholder `api:8080` upstream, not yet backed by an actual
  docker-compose service definition - see "Not yet done" below.

## System dependencies

The Api process requires the **`ffmpeg`** binary on `PATH` (Phase 12's
Reel Video Generator shells out to it - see [AI.md](AI.md)'s "Reel Video
Generator" for why a CLI dependency rather than a bundled library). On
this dev host it's installed as a native package
(`apt-get install ffmpeg`, Ubuntu's `jammy-updates` build, which includes
libx264/AAC encoders); `infrastructure/docker/api.Dockerfile` must install
it the same way in the container image (not yet updated to do so - see
"Not yet done" below). If `ffmpeg` isn't present, reel generation fails
per-asset with a sanitized error (same "one asset failing never aborts the
batch" rule as everything else), it does not crash the API or block the
rest of "Market This Property".

## Configuration

All environment-specific values are read from configuration/environment
variables — see `.env.example` for the full list. Nothing production-shaped
should ever be hardcoded into `appsettings.json` or committed; the
`appsettings.Development.json` secret/connection string checked into this
repo are explicitly dev-only placeholders (see [SECURITY.md](SECURITY.md)).

## Not yet done

- No CD pipeline (CI in `.github/workflows/ci.yml` builds and tests only,
  intentionally does not deploy — see the master spec's Phase 31).
- No Terraform/CloudFormation/IaC.
- No production Nginx config for the Api.
- No secrets-manager integration.
- `infrastructure/docker/api.Dockerfile` does not yet install `ffmpeg` -
  Docker packaging is Phase 33's scope, not attempted here; noted so it
  isn't silently missed when that phase lands.
