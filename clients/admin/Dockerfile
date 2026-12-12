# syntax=docker/dockerfile:1.29.0

# Stage 1: build the SPA bundle
FROM node:26.14.0-alpine@sha256:454d0b047f8c94058fee4e5c4c05c6ff84eb61989321c334cbb6f343f295a9eb AS build
# Install distribution fixes for the build tools covered by the image audit.
RUN apk upgrade --no-cache busybox busybox-binsh libcrypto3 libssl3 ssl_client tar
WORKDIR /app

# Install deps with a cached layer
COPY clients/admin/package.json clients/admin/package-lock.json ./
RUN npm ci

# Build
COPY clients/admin/ .
RUN npm run build

# Stage 2: serve via nginx
FROM nginx:1.30.8-alpine@sha256:8eb04fe3b385090e9aa02961f77398ad09b6bf33ab07f6669a5bb7acce22c0d3 AS runtime
WORKDIR /usr/share/nginx/html

# nginx alpine images need `envsubst` from gettext (it ships busybox without it).
RUN apk add --no-cache gettext && \
    apk upgrade --no-cache busybox busybox-binsh libcrypto3 libssl3 libxml2 libxslt ssl_client libexpat zlib

# Replace the default nginx site
RUN rm -rf ./* /etc/nginx/conf.d/default.conf
COPY clients/admin/docker/nginx.conf /etc/nginx/conf.d/default.conf

# Copy the built bundle, the runtime config template (outside the web root so
# it is never served), and the entrypoint
COPY --from=build /app/dist/ ./
COPY LICENSE NOTICE THIRD-PARTY-NOTICES.md /usr/share/doc/ghaylai/
COPY licenses/Tajawal-OFL.txt licenses/npm-licenses.csv /usr/share/doc/ghaylai/licenses/
COPY licenses/admin-web/lucide-react-LICENSE /usr/share/doc/ghaylai/licenses/admin-web/
COPY clients/admin/docker/config.json.template /etc/ghayl/config.json.template
COPY clients/admin/docker/docker-entrypoint.sh /docker-entrypoint.sh
RUN chmod +x /docker-entrypoint.sh

# Non-root: the nginx alpine image includes the `nginx` user (uid 101).
# We do NOT switch to it here because the upstream image's master process
# needs root to bind :80; nginx will fork workers as the `nginx` user on
# its own per its default config.

EXPOSE 80
ENTRYPOINT ["/docker-entrypoint.sh"]
