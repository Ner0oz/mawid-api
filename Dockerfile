FROM node:22-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:11.0.101 AS build
WORKDIR /source

# Restore first, so this layer is reused until a project file changes.
COPY global.json Directory.Build.props ./
COPY src/Mawid.Api/Mawid.Api.csproj src/Mawid.Api/
COPY src/Mawid.Domain/Mawid.Domain.csproj src/Mawid.Domain/
COPY src/Mawid.Infrastructure/Mawid.Infrastructure.csproj src/Mawid.Infrastructure/
RUN dotnet restore src/Mawid.Api

COPY .editorconfig ./
COPY src/ src/
COPY --from=web /web/dist/ src/Mawid.Api/wwwroot/
RUN dotnet publish src/Mawid.Api --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
# The base image listens on this port.
EXPOSE 8080
ENTRYPOINT ["dotnet", "Mawid.Api.dll"]
