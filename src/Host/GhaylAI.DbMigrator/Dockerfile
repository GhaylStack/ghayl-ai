# syntax=docker/dockerfile:1.29.0

FROM mcr.microsoft.com/dotnet/sdk:11.0.100@sha256:df45bb838cf806ad4436aac1bf2246187824dd6b87c7c6d08b35238a33a57112 AS build
WORKDIR /src

COPY global.json NuGet.Config ./
COPY src/ ./src/

# Project-level restore — the .dockerignore at repo root excludes src/Tests/
# which the solution file references, so `dotnet restore src/GhaylAI.slnx`
# would fail inside the build context. Project-level restore pulls the same
# transitive graph for our purposes.
RUN dotnet restore src/Host/GhaylAI.DbMigrator/GhaylAI.DbMigrator.csproj
RUN dotnet publish src/Host/GhaylAI.DbMigrator/GhaylAI.DbMigrator.csproj \
    -c Release \
    --no-restore \
    -o /publish

# Chiseled on purpose (compose). The csproj ContainerBaseImage (SDK publish, AWS)
# is full resolute: chiseled strips libgssapi_krb5, and Npgsql's GSSAPI probe
# then logs a noisy (benign) load error. See the API Dockerfile.
FROM mcr.microsoft.com/dotnet/aspnet:11.0.0-resolute-chiseled@sha256:d65614f569196c51b093c6ca79cd15c05ca048ab3b7308add972d04b225500c8 AS runtime
WORKDIR /app
COPY --from=build /publish .

USER $APP_UID
# Migrator reads DOTNET_ENVIRONMENT to pick appsettings.<env>.json overrides.
ENV DOTNET_ENVIRONMENT=Production
ENTRYPOINT ["dotnet", "GhaylAI.DbMigrator.dll"]
# Default command: apply migrations. Compose overrides with `command: ["apply"]`
# explicitly so it's grep-able in the compose file.
CMD ["apply"]
