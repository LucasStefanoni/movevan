# Imagem do Nginx público: serve o painel Angular e faz proxy de /api e /hubs para a API.
# Build a partir da raiz do repositório:
#   docker build -f frontend/admin-angular/Dockerfile -t rotavan-web .

FROM node:22-alpine AS build
WORKDIR /app
COPY frontend/admin-angular/package.json frontend/admin-angular/package-lock.json ./
RUN npm ci
COPY frontend/admin-angular/ ./
RUN npx ng build --configuration production

FROM nginx:1.27-alpine AS final
COPY deploy/nginx/rotavan.conf /etc/nginx/conf.d/default.conf
COPY deploy/nginx/proxy-api.inc /etc/nginx/conf.d/proxy-api.inc
COPY --from=build /app/dist/admin-angular/browser /usr/share/nginx/html
EXPOSE 80 443
