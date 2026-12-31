#!/bin/sh
# Usage: VINTAGE_STORY=/path/to/game ./build.sh   -> dist/CommunalWaypoints_1.0.0.zip
set -e
cd "$(dirname "$0")"
dotnet build -c Release -o bin/Release
mkdir -p dist && rm -f dist/*.zip
cd bin/Release && python3 -m zipfile -c ../../dist/CommunalWaypoints_1.0.0.zip modinfo.json CommunalWaypoints.dll CommunalWaypoints.pdb
