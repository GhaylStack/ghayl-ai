# syntax=docker/dockerfile:1.29.0

FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:6a14ece77c00a311b43289dd63ba7ae5aec70242374648fb9c32e629a1434f7d AS build
WORKDIR /src

COPY global.json NuGet.Config ./
COPY src/ ./src/

# Project-level restore — the .dockerignore at repo root excludes src/Tests/
# which the solution file references, so `dotnet restore src/GhaylAI.slnx`
# would fail inside the build context. Project-level restore pulls the same
# transitive graph for our purposes.
RUN dotnet restore src/Host/GhaylAI.DbMigrator/GhaylAI.DbMigrator.csproj --locked-mode
RUN dotnet publish src/Host/GhaylAI.DbMigrator/GhaylAI.DbMigrator.csproj \
    -c Release \
    --no-restore \
    -o /publish

# Chiseled on purpose (compose). The csproj ContainerBaseImage (SDK publish, AWS)
# is full resolute: chiseled strips libgssapi_krb5, and Npgsql's GSSAPI probe
# then logs a noisy (benign) load error. See the API Dockerfile.
FROM mcr.microsoft.com/dotnet/aspnet:11.0.1-resolute-chiseled@sha256:c0ae9f8e4c8d69cee1d66dbed6b0fcc9fbbe460ac20315ea4abd1fc11fc8adf6 AS runtime
WORKDIR /app
COPY --from=build /publish .
COPY LICENSE NOTICE THIRD-PARTY-NOTICES.md /usr/share/doc/ghaylai/
COPY licenses/nuget-licenses.csv licenses/legacy-licenses.json /usr/share/doc/ghaylai/licenses/
COPY licenses/packages/ /usr/share/doc/ghaylai/licenses/packages/
COPY src/ThirdParty/Finbuckle/LICENSE src/ThirdParty/Finbuckle/PROVENANCE.md /usr/share/doc/ghaylai/src/ThirdParty/Finbuckle/

USER $APP_UID
# Migrator reads DOTNET_ENVIRONMENT to pick appsettings.<env>.json overrides.
ENV DOTNET_ENVIRONMENT=Production
ENTRYPOINT ["dotnet", "GhaylAI.DbMigrator.dll"]
# Default command: apply migrations. Compose overrides with `command: ["apply"]`
# explicitly so it's grep-able in the compose file.
CMD ["apply"]
