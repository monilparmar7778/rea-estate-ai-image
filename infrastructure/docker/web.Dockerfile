# Production build for the Angular frontend, served via Nginx.
FROM node:20-alpine AS build
WORKDIR /src
COPY frontend/real-estate-ai-web/package*.json ./
RUN npm ci
COPY frontend/real-estate-ai-web/ .
RUN npm run build -- --configuration production

FROM nginx:alpine AS runtime
COPY --from=build /src/dist/real-estate-ai-web/browser /usr/share/nginx/html
COPY infrastructure/docker/nginx.conf /etc/nginx/conf.d/default.conf
COPY infrastructure/docker/nginx-app-locations.conf /etc/nginx/app-locations.conf
EXPOSE 80
EXPOSE 443
