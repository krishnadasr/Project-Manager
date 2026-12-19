# One image for the beta: the Angular SPA in wwwroot + the API (+ the outbox worker with Outbox__RunInApi=true).
# Build from the repo root: docker build -f src/api/Dockerfile .
FROM node:24-alpine AS web
WORKDIR /web
COPY src/web/package.json src/web/package-lock.json ./
RUN npm ci
COPY src/web/ ./
RUN npm run build && node scripts/check-csp.mjs

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY . .
# ReadyToRun: precompiled code shortens the cold start after scale-to-zero.
RUN dotnet publish src/api/Api.csproj -c Release -r linux-x64 --self-contained false -p:PublishReadyToRun=true -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
COPY --from=web /web/dist/web/browser ./wwwroot
USER $APP_UID
ENTRYPOINT ["dotnet", "Api.dll"]
