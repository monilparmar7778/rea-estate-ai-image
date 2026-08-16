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
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "RealEstateAI.Api.dll"]
