FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
ARG GOOGLE_WEB_CLIENT_ID
ARG REVISION
ENV EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID=$GOOGLE_WEB_CLIENT_ID
ENV EXPO_NO_DOTENV=1
RUN test -n "$GOOGLE_WEB_CLIENT_ID" && test -n "$REVISION" \
    && npm run export:web:dev \
    && node -e 'require("fs").writeFileSync("dist/release.json", JSON.stringify({revision: process.argv[1]}))' "$REVISION"

FROM caddy:2-alpine
COPY deployment/Caddyfile /etc/caddy/Caddyfile
COPY --from=build /app/dist /srv
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=3s --start-period=10s --retries=6 \
    CMD wget -q --spider http://127.0.0.1:8080/healthz || exit 1
