#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CORE_DIR="${CORE_DIR:-$ROOT_DIR/../downrange-ballistics-core}"
DEST_DIR="$ROOT_DIR/unity/Assets/Resources/Catalog"

if [[ ! -f "$CORE_DIR/data/ammo/starter-loads.json" || ! -f "$CORE_DIR/data/firearms/starter-firearms.json" ]]; then
  echo "ERROR: downrange-ballistics-core catalog not found under $CORE_DIR/data" >&2
  exit 1
fi

mkdir -p "$DEST_DIR"
cp "$CORE_DIR/data/ammo/starter-loads.json" "$DEST_DIR/starter-loads.json"
cp "$CORE_DIR/data/firearms/starter-firearms.json" "$DEST_DIR/starter-firearms.json"
echo "Synced starter-loads.json and starter-firearms.json from $CORE_DIR into $DEST_DIR"
