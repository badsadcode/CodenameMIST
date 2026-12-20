# Codename MIST

Something is wrong with Poland. A survival game in the making, by Bad Ideas Works.

Read the **[Death Log](https://badsadcode.github.io/CodenameMIST/)**.

## The first test (`game/`)

One small figure, one dark neighbourhood of real Warsaw, one torch, through chunky pixels. A test of the look, not a game.
It needs Godot 4.8 .NET, the .NET 10 SDK, Baltic Drive cloned beside this folder with its built map of Poland, and Tecton
(set `TECTON` to its folder). For the new roads: `python tools/read_osm.py poland.osm.pbf roads.txt` (a Geofabrik extract), then
`dotnet run -c Release --project tools/pack_roads -- roads.txt map/poland.roads`; without it the old ones stay.
Then run `python tools/borrow.py` once, let Godot import `game/`, and start `Play Codename MIST.bat`.

Map data © OpenStreetMap contributors (ODbL), also in the street lines the roads are made from (`map/poland.roads`). Elevation: GUGiK. Vegetation: Lumen. People: BadCharacters. Furniture: the Furniture Library pack (`game/Props/Furniture`).
Buildings and interiors: Tecton. Items and their
pictures: Baltic Drive (Tom, with Codex). Interface art by Spark with OpenAI ImageGen, for Bad Ideas Works. Pixel-art edge lines: Leo Peltola's
[Godot 3D pixel art demo](https://github.com/leopeltola/Godot-3d-pixelart-demo) (MIT).
