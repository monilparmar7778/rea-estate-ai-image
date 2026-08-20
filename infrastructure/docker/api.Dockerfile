# Production build for RealEstateAI.Api
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY backend/RealEstateAI.sln .
COPY backend/RealEstateAI.Api/*.csproj RealEstateAI.Api/
COPY backend/RealEstateAI.Application/*.csproj RealEstateAI.Application/
COPY backend/RealEstateAI.Domain/*.csproj RealEstateAI.Domain/
COPY backend/RealEstateAI.Infrastructure/*.csproj RealEstateAI.Infrastructure/
COPY backend/RealEstateAI.Tests/*.csproj RealEstateAI.Tests/
RUN dotnet restore RealEstateAI.Api/RealEstateAI.Api.csproj

COPY backend/ .
RUN dotnet publish RealEstateAI.Api/RealEstateAI.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# Phase 12's Reel Video Generator shells out to the system ffmpeg binary
# (see docs/AI.md's "Reel Video Generator") - a real runtime dependency,
# previously flagged in docs/DEPLOYMENT.md as missing from this image.
# Without it, reel generation fails per-asset with a sanitized error (the
# same "one asset failing never aborts the batch" rule as everywhere
# else) rather than crashing the container - but it should actually work
# in production, not just degrade gracefully.
RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg curl \
    && rm -rf /var/lib/apt/lists/*
# curl above is for the container healthcheck (docker-compose.yml) - the
# base aspnet image doesn't include it by default.

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .

# Pre-launch hardening (found during a real Docker build/run
# verification - the image previously ran as root with no USER
# directive at all): run as the base image's own built-in non-root user
# instead (mcr.microsoft.com/dotnet/aspnet:8.0 ships a real "app" user,
# UID 1654, for exactly this purpose - not something invented here).
# /app/storage - Storage:Provider=Local's write target, and
# docker-compose.yml's volume mount point - is created and chowned to
# that user *before* switching to it, so a fresh named volume inherits
# correct ownership on first mount instead of defaulting to root:root
# and failing every upload with a permission error.
RUN mkdir -p /app/storage && chown -R app:app /app
USER app

ENTRYPOINT ["dotnet", "RealEstateAI.Api.dll"]
