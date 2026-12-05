# syntax=docker/dockerfile:1.29.0

FROM node:26.14.0-alpine AS build
# Install distribution fixes for the build tools covered by the image audit.
RUN apk upgrade --no-cache busybox busybox-binsh libcrypto3 libssl3 ssl_client tar
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

FROM nginx:1.30.8-alpine AS runtime
WORKDIR /usr/share/nginx/html
RUN apk add --no-cache gettext && \
    apk upgrade --no-cache busybox busybox-binsh libcrypto3 libssl3 libxml2 libxslt ssl_client libexpat zlib
RUN rm -rf ./* /etc/nginx/conf.d/default.conf
COPY docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist/ ./
COPY docker/config.json.template /etc/fsh/config.json.template
COPY docker/docker-entrypoint.sh /docker-entrypoint.sh
RUN chmod +x /docker-entrypoint.sh
EXPOSE 80
ENTRYPOINT ["/docker-entrypoint.sh"]
