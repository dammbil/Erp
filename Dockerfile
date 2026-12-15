# --- 1. Frontend React ---
FROM node:22-alpine AS web
WORKDIR /web
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

# --- 2. API ASP.NET Core ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY backend/ ./
RUN dotnet restore Erp.Api/Erp.Api.csproj
RUN dotnet run --project Erp.Core.Checks -c Release
RUN dotnet publish Erp.Api/Erp.Api.csproj -c Release -o /out --no-restore

# --- 3. Image d'exécution ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0
# libgssapi : chargée par Npgsql (authentification Kerberos) — évite l'avertissement au démarrage
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
# Documents RH en PDF (modèles Word) : LibreOffice, ajouté seulement si ERP_PDF=true (image plus lourde d'environ 400 Mo)
ARG ERP_PDF=false
RUN if [ "$ERP_PDF" = "true" ]; then apt-get update && apt-get install -y --no-install-recommends libreoffice-writer-nogui fonts-dejavu fonts-liberation fonts-noto-core \
    && rm -rf /var/lib/apt/lists/*; fi
WORKDIR /app
COPY --from=api /out ./
COPY --from=web /web/dist ./wwwroot
# Reprise depuis un ancien SQL Server (TLS 1.0) : activé seulement par OPENSSL_CONF (voir docker-compose.yml)
COPY docker/openssl-sql-ancien.cnf ./openssl-sql-ancien.cnf
RUN mkdir -p /app/teif /app/keys
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Erp.Api.dll"]
