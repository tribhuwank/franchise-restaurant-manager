# Web gateway: the seven head office area apps, the outlet site and the hotel's desk, built into plain files and served by Caddy on port 3000.
# Anything that isn't a head office page goes to the customer website (the "shop" service).
FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
COPY packages/ui/package.json packages/ui/
COPY apps/home/package.json apps/home/
COPY apps/sell/package.json apps/sell/
COPY apps/menu/package.json apps/menu/
COPY apps/money/package.json apps/money/
COPY apps/people/package.json apps/people/
COPY apps/growth/package.json apps/growth/
COPY apps/admin/package.json apps/admin/
COPY apps/outlet/package.json apps/outlet/
COPY apps/hotel/package.json apps/hotel/
COPY apps/shop/package.json apps/shop/
RUN npm ci
COPY . .
# The API's public address is baked into the browser code at build time.
ARG NEXT_PUBLIC_API_URL
ENV NEXT_PUBLIC_API_URL=$NEXT_PUBLIC_API_URL NEXT_TELEMETRY_DISABLED=1
RUN node scripts/build.mjs home sell menu money people growth admin outlet hotel && node scripts/gateway.mjs /app/Caddyfile \
 && mkdir /srv-out && for z in home sell menu money people growth admin outlet hotel; do cp -r apps/$z/out /srv-out/$z; done

FROM caddy:2-alpine
COPY --from=build /app/Caddyfile /etc/caddy/Caddyfile
COPY --from=build /srv-out /srv
EXPOSE 3000
