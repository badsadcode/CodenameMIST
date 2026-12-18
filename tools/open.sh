#!/bin/bash
# Visits real buildings of every kind Tecton can plan: in by a door, up the stairs, out again. Four games at a time.
#   bash tools/open.sh <folder>
export GODOT="${GODOT:-/f/Godot4.8/Godot_v4.8-stable_mono_win64_console.exe}"
cd "$(dirname "$0")/.." || exit 1
export OUT="$1"; mkdir -p "$OUT"
printf '%s\n' \
  "tenements --kinds=kamienica,office,plain" \
  "houses --kinds=house,garages,farm" \
  "public --kinds=civic,shop" \
  "works --kinds=industrial,church" \
  "mdm --kinds=socrealism,brutalism --at=52.2222,21.0163" \
  "orthodox --kinds=orthodox_church --at=53.1330,23.1600" \
  "mosque --kinds=mosque --at=53.1784,23.8137" \
 | xargs -P4 -L1 bash -c 'timeout 500 "$GODOT" --path game --position -4000,-4000 -- --open="$OUT" "$@" > "$OUT/$0.txt" 2>&1 || echo "$0: exit $?"'
grep -hE '^\[Open\]|^\[Rooms\] .*(failed|no flight)|SHADER ERROR|^ERROR: \[|^USER ERROR' "$OUT"/*.txt | cut -c1-420
