#!/usr/bin/env bash
# Builds GrabSHellAgent (with the bridge for the browser extension), GrabKEYgen as one portable file and the extension.
set -euo pipefail
cd "$(dirname "$0")"
rm -rf dist
publish() { dotnet publish "src/$1" -c Release -r win-x64 --self-contained true -p:DebugType=none -o "$2" "${@:3}"; }
for project in Bridge Agent; do publish "$project" dist/GrabSHellAgent; done
publish KeyGen dist/keygen -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
mv dist/keygen/GrabKEYgen.exe dist/ && rm -rf dist/keygen
(cd extension && zip -qr ../dist/GrabSHellAgent-extension.zip . -x '*.DS_Store')
echo "dist/: $(ls dist | tr '\n' ' ')"
