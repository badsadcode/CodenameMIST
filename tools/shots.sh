#!/bin/bash
# The self-test: builds, walks the figure about, saves pictures to the folder given, prints timings and any errors.
#   bash tools/shots.sh <folder> [more game options, e.g. --at=52.23,21.01]
GODOT="${GODOT:-/f/Godot4.8/Godot_v4.8-stable_mono_win64_console.exe}"
cd "$(dirname "$0")/.." || exit 1
OUT="$1"; shift
mkdir -p "$OUT"
dotnet build game/Mist.csproj -nologo -v q 2>&1 | grep -E 'error|rror\(s\)' | sort -u
[ "${PIPESTATUS[0]}" = 0 ] || exit 1
timeout 420 "$GODOT" --path game --position -4000,-4000 -- --shots="$OUT" "$@" > "$OUT/log.txt" 2>&1
echo "exit $?"
grep -E '^\[(Test|MapData)' "$OUT/log.txt"
grep -iE 'error|exception' "$OUT/log.txt" | sort | uniq -c | sort -rn | head -20
