#!/bin/bash
# Walks into several blocks of flats at once (in by the door, up the stairs, into the rooms, out) and prints what failed.
#   bash tools/rooms.sh <folder> [how many, 4] [more game options]
GODOT="${GODOT:-/f/Godot4.8/Godot_v4.8-stable_mono_win64_console.exe}"
cd "$(dirname "$0")/.." || exit 1
OUT="$1"; N="${2:-4}"; shift; shift
for w in $(seq 0 $((N - 1))); do
  mkdir -p "$OUT/$w"
  timeout 240 "$GODOT" --path game --position -4000,-4000 -- --rooms="$OUT/$w" --which=$w "$@" > "$OUT/$w/log.txt" 2>&1 &
done
wait
for w in $(seq 0 $((N - 1))); do
  echo "== block $w"
  grep -E '^\[Rooms|^ERROR|SHADER ERROR' "$OUT/$w/log.txt" | grep -vE 'pieces of|right room, floor off by 0|fps' | cut -c1-420
done
