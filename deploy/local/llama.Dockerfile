# CPU preview runtime, pinned to the exact binary used by the acceptance run.
# Supports Linux x86_64; use your platform's llama-server for other architectures.
FROM ubuntu:24.04@sha256:168a88cc61bdd95c8f871e3903d4e0a525e340c2b28a70dadd6d1503ecc7c391 AS download
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl && rm -rf /var/lib/apt/lists/*
RUN curl --fail --location --retry 3 https://github.com/ggml-org/llama.cpp/releases/download/b12977/llama-b12977-bin-ubuntu-x64.tar.gz -o /tmp/llama.tar.gz \
    && echo '59087e9af2e630a53bc41949c297b69a34d8c2b5aa6b60e1aa1fe11804d0a76b  /tmp/llama.tar.gz' | sha256sum --check \
    && mkdir /opt/llama && tar -xzf /tmp/llama.tar.gz --strip-components=1 -C /opt/llama
FROM ubuntu:24.04@sha256:168a88cc61bdd95c8f871e3903d4e0a525e340c2b28a70dadd6d1503ecc7c391
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get upgrade -y --no-install-recommends \
    && apt-get install -y --no-install-recommends libstdc++6 libgomp1 libssl3t64 zlib1g libzstd1 ca-certificates \
    && rm -rf /var/lib/apt/lists/*
COPY --from=download /opt/llama /opt/llama
USER 10001:10001
EXPOSE 8099
ENTRYPOINT ["/opt/llama/llama-server"]
