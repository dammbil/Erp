#!/usr/bin/env bash
# Construit le paquet d'installation Windows (ERP-windows-x64-<version>.zip) depuis Linux, macOS ou WSL.
# Prérequis : SDK .NET 10, Node.js 22, zip.   Usage : installation/windows/construire-paquet.sh [version]
set -euo pipefail
racine="$(cd "$(dirname "$0")/../.." && pwd)"
version="${1:-$(date +%Y.%m.%d)}"
sortie="$racine/artefacts"
paquet="$sortie/ERP-windows-x64-$version"
rm -rf "$paquet" && mkdir -p "$paquet/app"

echo "==> Interface (React)"
( cd "$racine/frontend" && npm ci --no-audit --no-fund && npm run build )

echo "==> Programme (.NET autonome win-x64)"
dotnet run --project "$racine/backend/Erp.Core.Checks" -c Release
dotnet publish "$racine/backend/Erp.Api/Erp.Api.csproj" -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=false -p:Version="$version" -p:IncludeSourceRevisionInInformationalVersion=false -o "$paquet/app"
rm -rf "$paquet/app/wwwroot" && cp -r "$racine/frontend/dist" "$paquet/app/wwwroot"

echo "==> Scripts et documents"
cp -r "$racine/installation/windows/scripts" "$paquet/scripts"
cp "$racine/installation/windows/"*.cmd "$racine/installation/windows/LISEZMOI.txt" "$paquet/"
mkdir -p "$paquet/teif" && cp "$racine/teif/"*.xsd "$paquet/teif/" 2>/dev/null || true
# PowerShell 5.1 lit les scripts en UTF-8 seulement avec BOM
for f in "$paquet/scripts/"*.ps1; do
  head -c3 "$f" | grep -q $'\xef\xbb\xbf' || { printf '\xef\xbb\xbf' | cat - "$f" > "$f.tmp" && mv "$f.tmp" "$f"; }
done

( cd "$sortie" && rm -f "ERP-windows-x64-$version.zip" && zip -qr "ERP-windows-x64-$version.zip" "ERP-windows-x64-$version" )
echo "Paquet : $sortie/ERP-windows-x64-$version.zip"
