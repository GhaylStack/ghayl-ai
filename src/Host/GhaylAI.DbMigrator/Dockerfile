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

# Use the pinned API base to apply the signed Resolute glibc update for USN-9730-1.
FROM mcr.microsoft.com/dotnet/aspnet:11.0.1-resolute@sha256:ec42ae2b180bd5ac1bb71d9aa746edacde13428a75ebc4d859917742a63edc30 AS runtime
WORKDIR /app
RUN set -eu; \
    export DEBIAN_FRONTEND=noninteractive; \
    glibc_version=2.43-2ubuntu2.8; \
    sources=/tmp/ghayl-resolute-security.list; \
    printf '%s\n' 'deb [signed-by=/usr/share/keyrings/ubuntu-archive-keyring.gpg] https://security.ubuntu.com/ubuntu resolute-security main' > "$sources"; \
    apt_security() { \
        apt-get -o Dir::Etc::sourcelist="$sources" -o Dir::Etc::sourceparts=- \
            -o Acquire::Languages=none -o Acquire::https::Timeout=30 -o Acquire::Retries=1 \
            -o Acquire::AllowInsecureRepositories=false -o APT::Get::AllowUnauthenticated=false "$@"; \
    }; \
    apt_security update; \
    apt_security install -y --no-install-recommends --only-upgrade \
        "libc6=$glibc_version" "libc-bin=$glibc_version" "libc-gconv-modules-extra=$glibc_version"; \
    for package in libc6 libc-bin libc-gconv-modules-extra; do \
        test "$(dpkg-query -W -f='${Version}' "$package")" = "$glibc_version"; \
    done; \
    apt-get clean; \
    rm -f "$sources"; \
    rm -rf /var/lib/apt/lists/*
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
