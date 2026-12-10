# syntax=docker/dockerfile:1.29.0

# Local transcription CLI, compiled from a verified source archive for this architecture.
FROM ubuntu:24.04 AS whisper-build
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl cmake g++ make \
    && rm -rf /var/lib/apt/lists/*
RUN curl --fail --location --retry 3 https://codeload.github.com/ggml-org/whisper.cpp/tar.gz/96ec4d9823e9d0211944172da35f9f29134af990 -o /tmp/whisper.tar.gz \
    && echo '4d46e659151f31535b3947e322a58b0c604d3cbe93dfb284294e989a19d25ad7  /tmp/whisper.tar.gz' | sha256sum --check \
    && mkdir /whisper && tar -xzf /tmp/whisper.tar.gz --strip-components=1 -C /whisper \
    && cmake -S /whisper -B /whisper/build -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=OFF \
       -DWHISPER_BUILD_TESTS=OFF -DGGML_CUDA=OFF -DGGML_VULKAN=OFF -DGGML_METAL=OFF -DGGML_NATIVE=OFF \
    && cmake --build /whisper/build --target whisper-cli --config Release -j 1

# ── Build stage ─────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:6a14ece77c00a311b43289dd63ba7ae5aec70242374648fb9c32e629a1434f7d AS build
WORKDIR /src

# Copy the entire src/ tree so dotnet restore + publish have everything
# they need (Directory.Build.props / Directory.Packages.props / global.json
# centralize versions, so we can't easily prune to just one project).
# Note: src/Tests/ is excluded via .dockerignore — restore targets the API
# project directly (not the solution) to avoid referencing missing test projects.
COPY global.json NuGet.Config ./
COPY src/ ./src/

RUN dotnet restore src/Host/GhaylAI.Api/GhaylAI.Api.csproj --locked-mode
RUN dotnet publish src/Host/GhaylAI.Api/GhaylAI.Api.csproj \
    -c Release \
    --no-restore \
    -p:PlaywrightPlatform=linux \
    -o /publish

# The package grants execute permission only to the file owner. Set the mode before
# copying the published tree so the final image stores the Node binary only once.
RUN set -eu; case "$(dpkg --print-architecture)" in amd64) nodearch=linux-x64;; arm64) nodearch=linux-arm64;; *) exit 1;; esac; \
    chmod 0755 "/publish/.playwright/node/$nodearch/node"

# ── Runtime stage ──────────────────────────────────────────────────
# Chromium prints reports and invoices under the non-root API identity.
FROM mcr.microsoft.com/dotnet/aspnet:11.0.1-resolute@sha256:ec42ae2b180bd5ac1bb71d9aa746edacde13428a75ebc4d859917742a63edc30 AS runtime
ENV PLAYWRIGHT_BROWSERS_PATH=/ms-playwright
WORKDIR /app
# The bundled Node executable needs libatomic before it can install Chromium dependencies.
RUN --mount=type=bind,from=build,source=/publish/.playwright,target=/app/.playwright \
    set -eu; case "$(dpkg --print-architecture)" in amd64) nodearch=linux-x64;; arm64) nodearch=linux-arm64;; *) exit 1;; esac; \
    sed -i 's|http://archive.ubuntu.com|https://archive.ubuntu.com|g; s|http://security.ubuntu.com|https://security.ubuntu.com|g' /etc/apt/sources.list.d/ubuntu.sources; \
    printf 'Acquire::Retries "3";\nAcquire::https::Timeout "45";\n' > /etc/apt/apt.conf.d/80-ghayl-build; \
    apt-get update; \
    apt-get upgrade -y --no-install-recommends; \
    apt-get install -y --no-install-recommends libatomic1 libgomp1 tesseract-ocr tesseract-ocr-ara tesseract-ocr-eng poppler-utils ffmpeg; \
    ".playwright/node/$nodearch/node" .playwright/package/cli.js install --with-deps chromium; \
    chmod -R a+rX "$PLAYWRIGHT_BROWSERS_PATH"; \
    rm -rf /var/lib/apt/lists/* /etc/apt/apt.conf.d/80-ghayl-build
COPY --from=build /publish .
COPY LICENSE NOTICE THIRD-PARTY-NOTICES.md /usr/share/doc/ghaylai/
COPY licenses/nuget-licenses.csv licenses/legacy-licenses.json /usr/share/doc/ghaylai/licenses/
COPY licenses/packages/ /usr/share/doc/ghaylai/licenses/packages/
COPY src/ThirdParty/Finbuckle/LICENSE src/ThirdParty/Finbuckle/PROVENANCE.md /usr/share/doc/ghaylai/src/ThirdParty/Finbuckle/
COPY licenses/Tajawal-OFL.txt /usr/share/doc/ghaylai/licenses/
COPY --from=whisper-build /whisper/build/bin/whisper-cli /opt/whisper/whisper-cli
COPY --from=whisper-build /whisper/LICENSE /opt/whisper/LICENSE

USER $APP_UID
# Verify the bundled driver under the same identity used to render reports.
RUN set -eu; case "$(dpkg --print-architecture)" in amd64) nodearch=linux-x64;; arm64) nodearch=linux-arm64;; *) exit 1;; esac; \
    ".playwright/node/$nodearch/node" --version
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_ENVIRONMENT=Production
EXPOSE 8080
ENTRYPOINT ["dotnet", "GhaylAI.Api.dll"]
