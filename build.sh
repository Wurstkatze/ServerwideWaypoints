#!/bin/sh
# Usage: VINTAGE_STORY=/path/to/game ./build.sh   -> dist/ServerwideWaypoints_1.1.0.zip
set -e
cd "$(dirname "$0")"
dotnet build -c Release -o bin/Release
mkdir -p dist && rm -f dist/*.zip
cd bin/Release && python3 -m zipfile -c ../../dist/ServerwideWaypoints_1.1.0.zip modinfo.json ServerwideWaypoints.dll ServerwideWaypoints.pdb
