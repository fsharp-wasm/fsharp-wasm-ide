#!/usr/bin/env bash
# build.sh — compile the widget editor to WebAssembly GC:  dist/WidgetEditor.wasm
#
#   bash build/build.sh [--out dist]
#
# The compiler is the .NET tool of .config/dotnet-tools.json (FSharp.Wasm.Cli, command `fsharp-wasm`), restored here; `wasm-tools` must be on the PATH.  The page that runs the module: web/index.html (bash build/serve.sh).
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$ROOT/dist"
while [[ $# -gt 0 ]]; do
  case $1 in
    --out) mkdir -p "$2"; OUT="$(cd "$2" && pwd)"; shift 2 ;;
    *) echo "unknown argument: $1" >&2; exit 1 ;;
  esac
done
command -v wasm-tools >/dev/null || { echo "wasm-tools not found (cargo install wasm-tools)" >&2; exit 1; }

PROJECT="$ROOT/src/WidgetEditor.Browser"
mkdir -p "$OUT"
cd "$ROOT"
dotnet tool restore > /dev/null
${FW_WASM:-dotnet fsharp-wasm} "$PROJECT" --outDir "$OUT" --noCache
wasm-tools validate "$OUT/WidgetEditor.wasm" --features all
echo "built: $OUT/WidgetEditor.wasm ($(wc -c < "$OUT/WidgetEditor.wasm") bytes)"
