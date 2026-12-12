# syntax=docker/dockerfile:1.29.0

FROM node:26.14.0-alpine@sha256:454d0b047f8c94058fee4e5c4c05c6ff84eb61989321c334cbb6f343f295a9eb AS build
# Install distribution fixes for the build tools covered by the image audit.
RUN apk upgrade --no-cache busybox busybox-binsh libcrypto3 libssl3 ssl_client tar
WORKDIR /app
COPY clients/dashboard/package.json clients/dashboard/package-lock.json ./
RUN npm ci
COPY clients/dashboard/ .
RUN npm run build

FROM nginx:1.30.8-alpine@sha256:8eb04fe3b385090e9aa02961f77398ad09b6bf33ab07f6669a5bb7acce22c0d3 AS runtime
WORKDIR /usr/share/nginx/html
RUN apk add --no-cache gettext && \
    apk upgrade --no-cache busybox busybox-binsh libcrypto3 libssl3 libxml2 libxslt ssl_client libexpat zlib
RUN rm -rf ./* /etc/nginx/conf.d/default.conf
COPY clients/dashboard/docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist/ ./
COPY LICENSE NOTICE THIRD-PARTY-NOTICES.md /usr/share/doc/ghaylai/
COPY licenses/Tajawal-OFL.txt licenses/npm-licenses.csv /usr/share/doc/ghaylai/licenses/
COPY licenses/dashboard-web/lucide-react-LICENSE /usr/share/doc/ghaylai/licenses/dashboard-web/
COPY clients/dashboard/docker/config.json.template /etc/ghayl/config.json.template
COPY clients/dashboard/docker/docker-entrypoint.sh /docker-entrypoint.sh
RUN chmod +x /docker-entrypoint.sh
EXPOSE 80
ENTRYPOINT ["/docker-entrypoint.sh"]
