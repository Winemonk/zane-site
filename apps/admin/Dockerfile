FROM node:24-alpine AS build
WORKDIR /app
RUN corepack enable

COPY package.json pnpm-workspace.yaml pnpm-lock.yaml ./
COPY apps/web/package.json apps/web/package.json
COPY apps/admin/package.json apps/admin/package.json
COPY packages packages
RUN pnpm install --frozen-lockfile --prod=false

COPY apps/admin apps/admin
RUN pnpm --filter @zane/admin build

FROM caddy:2.8-alpine AS runtime
COPY --from=build /app/apps/admin/dist /usr/share/caddy
COPY apps/admin/Caddyfile /etc/caddy/Caddyfile
