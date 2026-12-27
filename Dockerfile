FROM node:24-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

# Projects first, to reuse the restore while they do not change.
COPY global.json Directory.Build.props ./
COPY src/Finances.Domain/Finances.Domain.csproj src/Finances.Domain/
COPY src/Finances.Infrastructure/Finances.Infrastructure.csproj src/Finances.Infrastructure/
COPY src/Finances.Api/Finances.Api.csproj src/Finances.Api/
RUN dotnet restore src/Finances.Api

COPY src/ src/
RUN dotnet publish src/Finances.Api --no-restore -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
COPY --from=web /web/dist ./wwwroot
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Finances.Api.dll"]
