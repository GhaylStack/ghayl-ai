FROM golang:1.26.11-alpine@sha256:ecb67f987aa1a57794c91d19ade7ae0209f2f0f5496aaef9e6ae85ddf92d02ab AS gosu
# The commit is gosu 1.20. Rebuild only this helper with the patched Go standard library.
WORKDIR /build
ENV CGO_ENABLED=0 GOTOOLCHAIN=local GOPROXY=https://proxy.golang.org
RUN go mod init ghaylai/gosu-build && \
    go get github.com/tianon/gosu@29b939aa5bd4dc588af765b8248f6e39150d2565 golang.org/x/sys@v0.44.0 && \
    go build -trimpath -o /go/bin/gosu github.com/tianon/gosu

# Install the notices from the exact source modules used in the statically linked helper.
RUN set -eu; mkdir -p /notices; \
    cp /go/pkg/mod/github.com/tianon/gosu@*/LICENSE /notices/gosu-LICENSE; \
    cp /go/pkg/mod/github.com/moby/sys/user@*/LICENSE /notices/moby-user-LICENSE; \
    cp /go/pkg/mod/golang.org/x/sys@v0.44.0/LICENSE /notices/x-sys-LICENSE; \
    cp /usr/local/go/LICENSE /notices/go-LICENSE

FROM postgres:18.7-alpine@sha256:0115267ab5a509022df9319c77be365cef335adb71556c75f60f5360ee247e71
# Exact fixes from the signed Alpine 3.24 repository used in the release scan.
RUN apk add --no-cache --upgrade \
    busybox=1.37.0-r32 busybox-binsh=1.37.0-r32 ssl_client=1.37.0-r32 \
    libcrypto3=3.5.10-r0 libssl3=3.5.10-r0 libxml2=2.13.9-r5
COPY --from=gosu /go/bin/gosu /usr/local/bin/gosu
COPY --from=gosu /notices/ /usr/share/doc/ghaylai-gosu/
RUN gosu --version && test "$(gosu postgres id -un)" = postgres
