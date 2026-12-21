#!/bin/bash
# Everything the figure has to be able to do: every kind of building, flats and their stairs, kerbs, walls, fences, the map, searching, the furniture's fit.
# Two games at a time (AT_ONCE=4 when nobody needs the machine: each takes some 2 GB of the graphics card, and four of them left
# Tom's own game a grey screen), and none is started while somebody plays; the longest first; their windows stay off-screen. Takes several minutes. Writes <folder>/done at the end.
#   bash tools/check.sh <folder>
export GODOT="${GODOT:-/f/Godot4.8/Godot_v4.8-stable_mono_win64_console.exe}"
cd "$(dirname "$0")/.." || exit 1
somebody_plays() { powershell -NoProfile -Command "if (Get-CimInstance Win32_Process -Filter \"Name like 'Godot%'\" | Where-Object { \$_.CommandLine -match '--path' -and \$_.CommandLine -notmatch '4000,-4000|--headless' }) { exit 0 } else { exit 1 }"; }
export -f somebody_plays
export OUT="$1"; mkdir -p "$OUT"; rm -f "$OUT/done"
dotnet build game/Mist.csproj -nologo -v q 2>&1 | grep -E 'error' | sort -u
[ "${PIPESTATUS[0]}" = 0 ] || { touch "$OUT/done"; exit 1; }
printf '%s\n' \
  "works --open=$OUT --kinds=industrial,church --many=6" \
  "kerbs2 --kerbs --at=52.2281,21.0040" "kerbs1 --kerbs" "fences --fences=$OUT/fences" \
  "public --open=$OUT --kinds=civic,shop" \
  "houses --open=$OUT --kinds=garages,house,farm" \
  "tenements --open=$OUT --kinds=kamienica,office,plain --at=52.2222,21.0163" \
  "mdm --open=$OUT --kinds=socrealism --at=52.2222,21.0163" \
  "orthodox --open=$OUT --kinds=orthodox_church --at=53.1330,23.1600" \
  "mosque --open=$OUT --kinds=mosque --at=53.1784,23.8137" \
  "flats0 --rooms=$OUT/f0 --which=0" "flats1 --rooms=$OUT/f1 --which=1" "flats2 --rooms=$OUT/f2 --which=2" "flats3 --rooms=$OUT/f3 --which=3" \
  "map --atlas=$OUT/map" "search --search=$OUT/search" "needs --needs=$OUT/needs" "water --water=$OUT/water" "infected --infected=$OUT/infected" "outline --outline=$OUT/outline" "sight --sight=$OUT/sight" "opens --opens=$OUT/opens" "opens2 --opens=$OUT/opens2 --at=52.2222,21.0163" "sounds --sounds=$OUT/sounds" "plots --plots=$OUT/plots" "rules --rules=$OUT/rules" "wounds --wounds=$OUT/wounds" "state --state=$OUT/state" "skills --skills=$OUT/skills" "people --people=$OUT/people" "pieces --pieces=$OUT/pieces" "roads --roads=$OUT/roads" \
 | xargs -P"${AT_ONCE:-2}" -L1 bash -c 'while somebody_plays; do sleep 5; done; timeout 900 "$GODOT" --path game --position -4000,-4000 -- "$@" > "$OUT/$0.txt" 2>&1 || echo "$0: exit $?"'
echo "== buildings"; grep -hE '^\[Open\].*(==|PROBLEM|no answer|built up)' "$OUT"/*.txt | cut -c1-400
echo "== flats"; for f in 0 1 2 3; do grep -hE 'in by the door|climbed|out again|failed|no flight' "$OUT/flats$f.txt" | cut -c9-120 | tr '\n' '|'; echo; done
echo "== kerbs, walls, fences, map"; grep -hE '^\[(Kerb|Wall)\]|^\[Fence\].*got over|^\[Map\].*travelled' "$OUT"/{kerbs1,kerbs2,fences,map}.txt | sort | uniq -c | cut -c1-220
echo "== the new roads"; grep -hE 'NewRoads\]|^\[Roads\].*(spots|early)|^\[Bridge\]' "$OUT/roads.txt" | cut -c1-420
echo "== searching, hunger, furniture"; grep -hE '^\[(Search|Needs|Water|Infected|Outline|Sight|Opens|Sounds|Plots|Rules|Wounds|State|Skills|People)\] (WRONG|all fine|[0-9])' "$OUT"/{search,needs,water,infected,outline,sight,opens,opens2,sounds,plots,rules,wounds,state,skills,people}.txt; grep -hE '^\[Pieces\].*sticks out at most ([3-9]|[0-9]{2,}) cm' "$OUT/pieces.txt" | cut -c1-160
# a setting that nothing reads would be a promise the game doesn't keep
for r in $(grep -oE "public static readonly Rule [A-Za-z]+" game/Game/Rules.cs | awk '{print $NF}'); do grep -rqE "Rules\.$r\b" game/Game --include=*.cs --exclude=Rules.cs --exclude=*Test.cs || echo "setting $r does nothing"; done
echo "== errors"; grep -hE 'SHADER ERROR|^ERROR: \[|^USER ERROR|^ERROR: .*(Kerb|Fence|Open|Rooms|Map)' "$OUT"/*.txt | sort | uniq -c | cut -c1-200
touch "$OUT/done"
