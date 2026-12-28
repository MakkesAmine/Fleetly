# Build from the root of the repository: docker build -f web/Dockerfile .
FROM node:24.22.3-alpine AS build
WORKDIR /source
ENV NG_CLI_ANALYTICS=false
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web ./
RUN npm run build

FROM nginxinc/nginx-unprivileged:1.30.6-alpine
COPY deploy/web/nginx.conf /etc/nginx/conf.d/default.conf
COPY deploy/web/direct.conf /etc/nginx/conf.d/00-visitor.conf
COPY --from=build /source/dist/fleetly-web/browser /usr/share/nginx/html
EXPOSE 8080
