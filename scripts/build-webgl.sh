#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
UNITY_BIN="${UNITY_BIN:-/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity}"
UNITY_PROJECT="$ROOT_DIR/unity"
BUILD_OUT="$UNITY_PROJECT/BuildOut/downrange"
PUBLIC_DIR="$ROOT_DIR/public"
LOG_FILE="$ROOT_DIR/webgl-build.log"

if [[ ! -x "$UNITY_BIN" ]]; then
  echo "ERROR: Unity editor binary not found at $UNITY_BIN" >&2
  echo "Set UNITY_BIN to your Unity 6000.7.1f1 executable path." >&2
  exit 1
fi

BUILD_MODE="${BUILD_MODE:-prod}"
if [[ "$BUILD_MODE" == "dev" ]]; then
  EXEC_METHOD="RangeWebGLBuilder.BuildDevelopmentWebGL"
else
  EXEC_METHOD="RangeWebGLBuilder.BuildProductionWebGL"
fi

echo "==> Building WebGL bundle ($BUILD_MODE) with Unity ($UNITY_BIN)..."
"$UNITY_BIN" \
  -batchmode \
  -quit \
  -buildTarget WebGL \
  -projectPath "$UNITY_PROJECT" \
  -executeMethod "$EXEC_METHOD" \
  -logFile "$LOG_FILE"

if [[ ! -d "$BUILD_OUT/Build" ]]; then
  echo "ERROR: Expected build output missing at $BUILD_OUT/Build (see $LOG_FILE)" >&2
  exit 1
fi

echo "==> Assembling public/ from web-overlay/ and Unity Build/..."
rm -rf "$PUBLIC_DIR"
mkdir -p "$PUBLIC_DIR/Build"
cp -R "$ROOT_DIR/web-overlay/." "$PUBLIC_DIR/"
cp -R "$BUILD_OUT/Build/." "$PUBLIC_DIR/Build/"
if [[ "$BUILD_MODE" == "dev" ]]; then
  for base in downrange.framework.js downrange.data downrange.wasm; do
    if [[ -f "$PUBLIC_DIR/Build/$base" && ! -f "$PUBLIC_DIR/Build/$base.unityweb" ]]; then
      mv "$PUBLIC_DIR/Build/$base" "$PUBLIC_DIR/Build/$base.unityweb"
    fi
  done
fi

echo "==> Verifying build artifacts and Cloudflare 25 MiB per-file limit..."
python3 - "$PUBLIC_DIR" "$BUILD_MODE" <<'PY'
import os, sys
from pathlib import Path

pub = Path(sys.argv[1])
mode = sys.argv[2]
required = [
    "index.html",
    "app.js",
    "styles.css",
    "404.html",
    "_headers",
    "favicon.svg",
    "favicon.ico",
    "og-range.png",
    "Build/downrange.loader.js",
    "Build/downrange.framework.js.unityweb",
    "Build/downrange.data.unityweb",
    "Build/downrange.wasm.unityweb",
]
max_bytes = (200 if mode == "dev" else 25) * 1024 * 1024
total = 0
for rel in required:
    p = pub / rel
    if not p.is_file():
        sys.exit(f"ERROR: missing required file: {p}")

for p in sorted(pub.rglob("*")):
    if p.is_file():
        sz = p.stat().st_size
        total += sz
        if sz > max_bytes:
            sys.exit(f"ERROR: {p} exceeds 25 MiB Cloudflare limit ({sz} bytes)")
        print(f"  {str(p.relative_to(pub)):42s} {sz / 1048576:6.2f} MB")

print(f"TOTAL public/: {total / 1048576:.2f} MB (all files within 25 MiB Cloudflare limit)")
PY
