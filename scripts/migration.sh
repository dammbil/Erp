#!/usr/bin/env bash
# Crée une migration EF Core à partir des changements du modèle (sans base de données ni SDK .NET installé : tout se fait dans Docker).
#   ./scripts/migration.sh Initial              → première migration (ligne de base de la base actuelle)
#   ./scripts/migration.sh AjoutChampXYZ        → migrations suivantes
#   ./scripts/migration.sh --supprimer          → retire la dernière migration (si elle n'est pas encore déployée)
# Les fichiers sont générés dans backend/Erp.Api/Data/Migrations : à committer avec le code.
set -euo pipefail
cd "$(dirname "$0")/.."
NOM="${1:?Usage : $0 NomDeLaMigration | --supprimer}"
if [ "$NOM" = "--supprimer" ]; then CMD="dotnet ef migrations remove --force"; else CMD="dotnet ef migrations add \"$NOM\" -o Data/Migrations"; fi
docker run --rm -v "$PWD/backend:/src" -w /src/Erp.Api -u "$(id -u):$(id -g)" -e HOME=/tmp -e DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  mcr.microsoft.com/dotnet/sdk:10.0 bash -c "dotnet tool install --tool-path /tmp/outils dotnet-ef --version '10.*' >/dev/null && export PATH=\$PATH:/tmp/outils && $CMD"
echo "Migration prête dans backend/Erp.Api/Data/Migrations — vérifiez-la, puis : git add backend/Erp.Api/Data/Migrations && git commit && docker compose up -d --build"
