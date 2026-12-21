# Codename MIST (MGŁA)

A separate game from Baltic Drive: top-down survival in a real-map Poland where Chernobyl went differently.
"MIST" and "MGŁA" are code names. If `HANDOFF.md` is present locally, read it first; it is private and stays out of git.

## Still Tom's to decide
The year it is set in, the final engine (the test runs in Godot), the number of players, the title. Ask; don't pick, and don't announce them in the devlog.

## The first test (`game/`)
- Every decision and its reason goes in `docs/DECISIONS.md`.
- The aim is Project Zomboid's depth (`docs/SURVIVAL.md`: the rules and the order). Every rule's number is a setting: a line in
  `Rules.cs`, added together with what it sets; the player's copy is `sandbox.json`. Check: `-- --rules=<folder>`. Tests use the
  normal values, never the player's. Ideas from Project Zomboid, never its code, texts or files.
- Godot 4.8 .NET at `F:\Godot4.8`, .NET 10 (Tom's choice, 18 December 2026).
- **Baltic Drive is read-only from here.** `game/Mist.csproj` compiles its map, terrain, building and tree source from its own
  folder; `tools/borrow.py` copies its art and shaders into `game/` (not in git) and adds our small changes to the copies. Never edit
  the copies: change the script. `game/Game/Stubs.cs` stands in for what we don't borrow. The plan is a library both games share.
- `Eye.cs`: the small picture and the camera that stands on whole pixels. `Look.cs`: the moods and the Tab menu. `Night.cs`:
  moon, street lamps, eyes. `PolandMap.cs` and `Atlas.cs`: the map (M) and its pictures of the whole country. `Air/`: mist and outlines, and the final colours.
- `Rooms.cs` and `Air/room.gdshader`: buildings you can walk into. Tecton makes the insides; the game uses the fixed version named
  in `tools/borrow.py` (fetched into `lib/Tecton`, not in git). Never edit it here, never point at Tecton's working folder; mistakes go in `TECTON_FIXES` there and
  in `docs/FOR_TECTON.md`.
- `NewRoads.cs`: Roadworks' roads, all over Poland, made while you play in pieces of 256 m (our road library, `E:/Claude/Projects/Roadworks`,
  at the version fixed in `tools/borrow.py`; never edit `lib/Roadworks`). The street lines are in `map/poland.roads` (not in git;
  `RoadStore.cs`), made from the same .osm.pbf as Baltic Drive's map by `tools/read_osm.py` and `tools/pack_roads`. Four of Baltic
  Drive's files are compiled from changed copies in `lib/Baltic` (CODE in `tools/borrow.py`): run it after Baltic Drive changes.
  Check: `-- --roads=<folder>` (`--old`: the old roads; `--bridge`: only most Poniatowskiego, on foot over and under it;
  `--only=start,torun`: only those places; `--ride`: speed on the way, run it alone). Tunnels are still Baltic Drive's.
- `Furniture.cs`: which models stand for which of Tecton's furniture. After changing it: `-- --pieces=<folder> --bright` (does it fit,
  and a picture of each kind).
- `Stash.cs` owns the backpack and everything in furniture; `PackScreen.cs` only asks it. What is found where: `game/Data/loot.json`
  (ours), laid over Baltic Drive's by `tools/borrow.py`: run that after changing it. Check: `-- --search=<folder>`.
- `Body.cs`: hunger, thirst, health and what food does; `Signs.cs`: what the screen says about it. Check: `-- --needs=<folder>`
  (how long you last, how much a flat holds, eating, dying). Other tests don't get hungry.
- `TheOnesBefore.cs`: shows those who died where they fell; `Stash.cs` keeps who lies where (`Gone`) and what's on them.
- `Waters.cs`: which tap, well, river or cooker is in front of you and what G does there; `Stash.cs` keeps what's left in the
  taps. Check: `-- --water=<folder>`. Anything that takes a moment (eating, filling) is a `Job` in `Main.cs`.
- `Horde.cs` (who lives where, your footsteps, noise), `Infected.cs` (one of them), `Fighting.cs` (hitting back), `Feet.cs` (how
  you and they walk). Check: `-- --infected=<folder>`; what a crowd costs: add `--crowd` and run it alone. Other tests have none
  about, except `--shots`, where they do no harm.
- `Outlines.cs`: who your figure sees though a building hides them from the camera (green lines drawn by `Air/screen.gdshader`).
  Check: `-- --outline=<folder>` (`--cost`: what they take; alone).
- `Sight.cs`: what your figure sees and remembers (black, dimmed, shown; drawn by `Air/air.gdshader`). Check: `-- --sight=<folder>`
  (`--cost`: alone). Other tests see everything, except `--shots` and `--opens`.
- `Openings.cs`: buildings that hide you open as a whole (building.gdshader in `tools/borrow.py`, `Air/room.gdshader`).
  Check: `-- --opens=<folder>`, also with `--at=52.2222,21.0163`.
- `Sounds.cs` (what is heard, where from, behind what), `SoundMaker.cs` (every sound made in code). A recording in `game/Sounds/` (not in
  git) with the same name takes over: `docs/SOUND_SPEC.md`. Check: `-- --sounds=<folder>` (also writes each made sound as a file). Tests are mute.
  New recordings in `Inbox/Sounds`: `python tools/cut_sounds.py`.
- `Plots.cs`: level ground under and round buildings. Check: `-- --plots=<folder>` (`--before`: without it).
- `Wounds.cs` (half of `Body`: wounds, bandages, the illness), `WoundsPanel.cs` (half of `PackScreen`: H). Those before you who rise
  are `Infected` with a `gone/` key; the stash's `Gone` says whether they lie, walk or are down for good. Check: `-- --wounds=<folder>`.
- Art Tom brings: `docs/ART_SPEC.md`. Balance of fights: `-- --infected=<folder> --duels=<weapon or hands>`; one fight proves nothing.
- `State.cs` (a third of `Body`: breath, sleep, load, fear, warmth, wet), `Sleeping.cs` (half of `Main`: Z). Check: `-- --state=<folder>`.
  `Art.cs` draws the interface's pictures (`game/UI/`).
- `Skills.cs` (`Body.Can`: what is learnt, what each level changes, which books help), `SkillsScreen.cs` (K). Our own things (books so
  far) are in `game/Data/items.json`, added to Baltic Drive's by `tools/borrow.py`: run it, then import. Check: `-- --skills=<folder>`.
- `Person.cs` (jobs, traits, names, looks; `Body.Who`, `Body.Mod`), `PersonScreen.cs` (asked before each life). A saved record must not
  save what's worked out: `[JsonIgnore]`. Check: `-- --people=<folder>`.
- Water: Baltic Drive's, with our changes to the copy in `tools/borrow.py` (WATER), waves run by `Main.Waves`. Look at it and time it
  alone: `-- --lake=<folder>` (`--still`: without waves).
- Noise in shaders: hash whole numbers (air.gdshader). The usual `fract()` hash tears this far from the map's centre.
- Movement: `Figure.cs`; after touching it, run the game with `-- --kerbs` (stuck 0 times, no wall slide
  above its limit) and `-- --fences=<folder>`. `bash tools/rooms.sh <folder>` walks into four
  blocks of flats and up every stair; `bash tools/open.sh <folder>` visits real buildings of every other kind. `-- --atlas=<folder>` checks the map and travelling. Add `--position -4000,-4000`
  before the `--` so that the test windows stay out of Tom's way.
- Check: `bash tools/shots.sh <folder>` builds, walks about, saves pictures and timings. Look at the pictures.

## The Death Log (`devlog/`)
- One static page, no build step. Pushing to `main` publishes it through `.github/workflows/devlog.yml`.
- The idea: a Polish stairwell wall. Entries are black-bordered notices, newest first; each ends with what "passed away" that day
  (an idea, a bug, a free evening). Jokes are about us and the fiction, never about the real victims of Chernobyl.
- Written for people who have never made a game: no jargon, no engine or file names.
- Be honest: a drawing is called a drawing, and nothing is claimed before it works. No invented quotes.
- `?air=green|mist|alarm` opens the page in one of its three looks.
- `img/share.png` is the picture shown when the link is shared: a 1200x630 capture of the top of the page.
