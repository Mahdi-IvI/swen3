# Erste Bauphase: Node installiert Pakete und erstellt die statischen Angular-Dateien.
FROM node:22-alpine AS build
WORKDIR /app

COPY package*.json ./
RUN npm ci

COPY . .
RUN npm run build

# Zweite Bauphase: Nginx liefert die fertige Website aus und leitet API-Aufrufe weiter.
FROM nginx:alpine
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist/document-management-frontend/browser /usr/share/nginx/html
EXPOSE 80
