# Decisions

Newest last. Tom decides how things look and feel; the reason is written down with each one.

- **D1, 18 Dec 2026. A separate game in its own repository**, not a mode of Baltic Drive. (Tom)
- **D2, 18 Dec 2026. The test runs on Godot 4.8 .NET and .NET 10.** (Tom) The engine of the final game is still open.
- **D3, 18 Dec 2026. Baltic Drive's world is used read-only**, compiled from its folder, its art copied by `tools/borrow.py`.
  Cheapest way to see the look; a library both games share comes later, agreed with Baltic Drive first.
- **D4, 18 Dec 2026. The look works.** Tom after the first walk: "I love it." Small picture, pixel camera, real lights.
- **D5, 18 Dec 2026. The look settings stay in the final game.** Players choose how it looks: air, pixel size, outlines,
  colours, camera. (Tom) So every new look setting belongs in `Look.cs` and is saved.
- **D6, 18 Dec 2026. Movement like Project Zomboid.** (Tom) You look where you walk; right mouse (or Ctrl) aims at the mouse,
  and then you step slowly any way, slower backwards. Walk, Shift jog, Alt sprint, C sneak.
- **D7, 18 Dec 2026. The figure's body rides 40 cm above the ground and the ground under its feet is measured with a ray**,
  so it steps over kerbs. Godot's own separation-ray shape stalled where road surfaces overlap. A capsule on the ground met
  the 12 cm kerbs at 53 degrees, which counts as a wall: stuck on 4 of 20 climbs, now 0 (`--kerbs`).
- **D8, 18 Dec 2026. Mist is weather, not the premise.** (Tom) Most nights are clear; mist gathers now and then. The game is a
  survival game closer to Project Zomboid than to Scavland. "MIST" stays a code name only.
- **D9, 18 Dec 2026. Eyes in the dark: off**, kept as a setting until Tom decides.
- **D10, 18 Dec 2026. Buildings are never cut open.** (Tom, replacing the slices of the first test) If one hides you, turn the
  camera. When buildings have interiors, the floors above you simply disappear while you're inside. Leaves in the way still
  thin out round the player: that stays.
- **D11, 18 Dec 2026. Walls take the speed that goes into them.** Godot's `MoveAndSlide` handed all of it to the slide, so
  pushing at a wall ran you along it at full pace (1.79 m/s where 0.9 was right). `Figure.Slide` does it now.
- **D12, 18 Dec 2026. Over fences** (Tom): Space vaults up to 1.25 m and climbs up to 2.7 m; jogging or sprinting at a low one
  hurdles it. Only thin things with ground to land on, so no roofs. The clips are the BadCharacters body's own.
- **D13, 18 Dec 2026. The map (M)**, after Baltic Drive's, but out to all of Poland; T travels to the mouse. (Tom) The country's
  pictures are drawn once from the map data (about 6 minutes, 60 MB) into `user://atlas`.
- **D14, 18 Dec 2026. A high-fidelity style beside the pixels**, in the look menu. (Tom: "so tempted") Same world, whole window,
  smooth edges, better shadows and bounced light. Both stay until Tom says otherwise.
- **D15, 18 Dec 2026. Interiors are Tecton's; MGŁA only shows them.** (Tom) No rooms are generated here and Tecton isn't changed
  from here. The game uses one fixed version of it (`TECTON_VERSION` in `tools/borrow.py`), because Tecton keeps changing and a
  building must have the same rooms tomorrow. Moving to a newer one is a choice: change the line, run the tests, look.
- **D16, 18 Dec 2026. Blocks of flats open first** (`Rooms.Open`: prl_block, apartments), to see whether it feels right from
  above. Tecton's other kinds (tenements, houses, offices, shops, schools, churches...) wait there for a word each.
- **D17, 18 Dec 2026. Indoors** the floors above you go, from the roof down, and come back when you leave. Walls between the
  camera and you open round you like leaves do; the look menu has low walls instead. (Low is the usual since D72.) Shadows keep the whole building, so rooms
  are dark, and your light stays in your room.
- **D19, 19 Dec 2026. You're inside only if you came in through a street door.** The outline isn't enough: a ground floor can be
  set back under it, and the pavement there let the figure walk through the wall.
- **D18, 18 Dec 2026. Feet have width** (20 cm round the middle): between Tecton's flights and landings there is a gap as thin as
  a hair, and a figure standing on a single point fell through it.
- **D20, 19 Dec 2026. Every kind of building opens** (Tom, replacing D16): all the styles Tecton can plan, so a new kind in a newer
  Tecton opens by itself. A building it can't plan stays shut. `bash tools/open.sh <folder>` visits real ones of each kind.
- **D21, 19 Dec 2026. Halls and churches are cut 3.2 m above the floor**, not at their ceiling, or their walls would hide them.
- **D22, 19 Dec 2026. Mistakes in Tecton are mended in our pinned copy only**, by `TECTON_FIXES` in `tools/borrow.py`, and written up
  for Tecton in `docs/FOR_TECTON.md`. The script stops when a newer version has changed the mended place. First one: doorways and
  windows shrank on walls turned against the map's axes.
- **D23, 19 Dec 2026. Light lines along edges, to try** (Tom found them): from Leo Peltola's MIT-licensed "Godot 4 3D Pixelart
  Shader Demo" (`Air/pixel_edges.gdshaderinc`, with its licence). In the look menu under "Lines": Dark (as before), Dark and light
  (edges catch the light that is there), Peltola (as in the demo, where edges lean towards white and so glow at night). They cost
  nothing measurable. Dark stays the default until Tom picks.
- **D24, 19 Dec 2026. Tecton moves to `5d7b283`**, which has the doorway fix of D22 (its only code change since `6eac8cb`), so our
  patch is gone and `TECTON_FIXES` is empty. `bash tools/check.sh <folder>` runs every check; use it before and after moving the pin.
- **D25, 19 Dec 2026. Baltic Drive stays on the old BadBuilding** until Tecton is more polished. (Tom) So the two games' buildings can
  differ for now, and Baltic Drive keeps the shrunken openings of D22. Nothing to do from here; the mend is in
  `docs/FOR_TECTON.md` should the old copy ever want it.
- **D26, 19 Dec 2026. Real furniture** from the pack Tom gave (101 low-poly models, `game/Props/Furniture`). Tecton still decides what
  stands where; `Game/Furniture.cs` puts models, or small sets of them, into the same space, and keeps Tecton's own shape where
  nothing suits (coat racks, pews, altars, vehicles). A flat's chairs and kitchen match, and stay the same every visit.
- **D27, 19 Dec 2026. No television sets**: the pack's don't look right. (Tom) Living rooms get the low cabinet without one.
- **D28, 19 Dec 2026. Shop shelves are bare** with the new models, where Tecton drew goods. It suits the story; searching will decide
  what is left on them.
- **D29, 19 Dec 2026. Searching and the backpack.** (Tom: "Start searching") R searches the furniture within reach, I opens the
  backpack: 8 x 6 squares and 14 kg. The first look into a piece takes 1.1 s; you can walk with the screen open. Items, pictures,
  squares and the rolling of finds are Baltic Drive's (read-only, like the rest); the screen and the rules of who may move what are
  ours. The numbers are first guesses.
- **D30, 19 Dec 2026. One place owns what lies where** (`Stash.cs`). The screen asks it to move things and never changes a list itself,
  so that with more players it can live on one machine and nobody takes the same tin twice. What a piece holds is rolled from its
  name in the world, the same for everybody, and remembered from the first look on, in `user://stash.json`.
- **D31, 19 Dec 2026. The finds fit the place**: our own lists (`game/Data/loot.json`) for shops (about two shelves in three are bare),
  offices, schools, workshops, garages, stores, lockers, sacristies, washrooms and bookcases, laid over Baltic Drive's.
- **D32, 19 Dec 2026. Hunger and thirst.** (Tom: "Start hunger and thirst") Baltic Drive's speeds: full to empty in 45 minutes
  (food) and 30 (water) standing still, a fifth faster walking, two and a half times as fast sprinting. Unlike there, nothing is
  eaten by itself: E over a thing in the backpack, three seconds, at walking pace. Measured: somebody new is thirsty after 8 minutes
  of walking and dead after 24; an average flat round the start holds food for 21 minutes of walking and drink for 7.
- **D33, 19 Dec 2026. The screen says nothing while you're fine**: signs at the right edge only when something is wrong, as in
  Project Zomboid; exact bars under the backpack. Thirst takes the sprint away, weakness slows every pace.
- **D34, 19 Dec 2026. Dying: somebody else starts with nothing in the same world**, at the starting place; what was opened stays
  as it was left. A first version for Tom to judge: the backpack is lost with its owner.
- **D35, 19 Dec 2026. The body is saved in the stash's file** (`Body.cs`, kept by `Stash.cs`), so that a tin is never both eaten and
  still in the backpack.
- **D36, 19 Dec 2026. Your old self stays where it fell, backpack and all** (Tom: "Build that"; replaces the lost backpack of D34).
  The things move to the body the moment you die and are saved at once, so leaving on the last page neither loses nor doubles them;
  the game then starts with somebody new. Bodies remember their building and floor and are seen only when that floor is. Crosses
  on the map show where, and pale ones have nothing left. They never go away.
- **D37, 19 Dec 2026. Water.** (Tom: "Start on water") G does what the place calls for: boil, fill an empty bottle, or drink.
  A tap gives only what stayed in the pipes: two in five are dry, the others hold half a bottle to two and a half, the same for
  everybody, and it's remembered. Endless taps would have made thirst pointless. Wells, hand pumps and springs are the real map's,
  clean and endless. Rivers and lakes are endless and make you ill unless boiled: at any kitchen cooker, with matches or a lighter
  (not used up), eight seconds. Measured: the taps add 21 minutes of walking to the 7 a flat's bottles hold; food is 21.
- **D38, 19 Dec 2026. The danger is infected people** (Tom: "Infected people"). Slow (1.2 to 1.6 m/s; a walk is 1.8), easy alone,
  deadly together: four at once, standing still, leave you 25 to 45 of 100 health with a hammer or bare hands. Why they are
  infected, and what they're called, is Tom's to write; nothing about it is in the game.
- **D39, 19 Dec 2026. Where they live follows from the map** (how much of the ground is built on), in squares of 48 m with fixed
  names, so it's the same for everybody; the stash remembers who was killed. Within 78 m: 3 at the start, 13 on Marszalkowska, 1 in a
  village, 0 in the forest. They appear between 34 and 78 m away, never in view at the usual distance.
- **D40, 19 Dec 2026. They follow your own footsteps**, no route-finding: through doors and up stairs because you went there. They
  can't climb, so fences matter. They see in front of them, through
  wire fences too (15 m, 20 with your torch on, 8 when you sneak) and hear you (1.5 m
  sneaking, 5 walking, 13 jogging, 22 sprinting). One that sees you makes those within 9 m look up.
- **D41, 19 Dec 2026. Fighting**: the left button uses the best of axe, hammer, kitchen knife, saucepan, screwdriver and scissors in
  the backpack, or shoves; Space shoves one in front of you (else it climbs); one lying down gets the boot. First numbers, in
  `Fighting.cs`.
- **D42, 19 Dec 2026. As close to Project Zomboid as possible, and as deep** (Tom): survival, traits, skills, infection, and a settings
  file for the game and the server. The plan is `docs/SURVIVAL.md`.
- **D43, 19 Dec 2026. Your old self gets up again** (Tom: "Yes, let them rise"). Not built yet: it belongs with infection, which
  decides who rises and when.
- **D44, 19 Dec 2026. `sandbox.json`, one file for every rule**, written and explained by the game, read again as soon as it's saved.
  Plain JSON with `//` lines. Our own `Rules.cs` replaces Baltic Drive's Sandbox, which had two numbers of ours; its items now ask ours.
  Project Zomboid's installation and the settings of Tom's server were read for ideas only: nothing of them is in the game or the repo.
- **D45, 19 Dec 2026. No empty settings**: `tools/check.sh` reports any that nothing reads.
- **D46, 19 Dec 2026. Wounds.** (Tom: "Start on wounds") A blow bruises, scratches, cuts or bites, in one of eleven places; from
  behind it bites three times as often. A wound bleeds until it's bandaged or clots, gets dirty when open or under a dirty bandage,
  festers from half dirty on, and then doesn't heal. Legs slow you, arms and hands make you slow and weak, pain takes some of both.
  Measured: a bite left alone kills in 13 minutes, a deep cut in under two hours, a scratch heals; bandaged they heal in 70, 36 and 12.
- **D47, 19 Dec 2026. Infection, and nobody tells you.** A bite always gives it, a deep cut one time in four, a scratch one in fourteen:
  one blow in five from in front. Two to three days (hours of play), worse from the middle on, no cure. A festering wound brings the
  same words ("Queasy", "Feverish"), so you can't be sure. The settings hold the chances, the days and who rises.
- **D48, 19 Dec 2026. Getting up again.** Whoever dies with it gets up within a minute where they lay, in the same clothes, with the
  backpack, and is one of the infected; it keeps its place while you're away. Put down, it stays down and can be searched. Everybody
  now wears the backpack they carry.
- **D49, 19 Dec 2026. Medicine does different things**: bandages (clean), makeshift ones and rags (not clean), plasters (scratches
  only), disinfectant (cleans), first aid kits (clean, dress and give some health), painkillers (ten minutes). H shows your wounds with
  the best thing you have for each.
- **D50, 19 Dec 2026. Weapons stagger by their weight.** Ten staged fights each (`--infected --duels=hammer`) showed a hammer losing to
  bare hands against four: it struck too slowly to keep them reeling. Now heavy ones stagger for longer and drive back the next one.
  Against four, standing still: axe, hammer, saucepan and knife win ten of ten (80, 95, 88 and 56 health left), bare hands six. Easy with
  a heavy one; being out of breath is meant to limit it.
- **D51, 19 Dec 2026. The signs are called badoodles** (Tom). What's needed is in `docs/ART_SPEC.md`; one dropped into `game/UI/Badoodles/`
  under its name is used at once, the borrowed icon until then.
- **D52, 19 Dec 2026. How you feel** (Tom: "Start on that"): breath, tiredness, load, fear, cold, hot and wet, each with a cause, a
  cost and a cure. Measured: a sprint lasts 40 s (26 with 11 kilos), breath is back in 45 s (113 worn out), tired after 37 minutes
  awake, asleep on your feet after 54. At -10 degrees you die of cold in 41 minutes outside; at the normal 7 you don't.
- **D53, 19 Dec 2026. Sleeping** in a bed or on a sofa (Z): a night is 20 minutes of the world's clock in 12 seconds. Hunger, wounds and
  the illness go on. Anybody after you wakes you, and so does any key. `sleep_needed` switches it off, for servers.
- **D54, 19 Dec 2026. The air is one number** (`degrees_outdoors`) until there is weather, and everybody's clothes are worth 12 degrees
  until clothes can be changed. Getting wet only happens in rivers and lakes.
- **D55, 19 Dec 2026. Breath balances the weapons**: four at once, ten fights each, leave 68 health and 43 breath with an axe, 86 and 35
  with a hammer, 53 and 67 with a knife. Enough for four, not for the next four. Bare hands win six of ten.
- **D56, 19 Dec 2026. Spark's interface art is in** (the second of two sets: it reads better small): badoodles, body, frames, map crosses.
- **D57, 19 Dec 2026. Skills** (Tom: "Do skills first"): ten, 0 to 10, learnt by doing: fitness, strength, running, sneaking, axes, blunt
  weapons, blades, brawling, first aid, searching. Only what changes something today; cooking, carpentry and the rest come with what
  they're for. Fitness and strength start at 5, where they change nothing, so somebody new is exactly as before. Each level takes half
  as much again as the last: a weapon's first takes about 4 kills, the fifth 53, the tenth 523.
- **D58, 19 Dec 2026. Books don't teach, they make you learn three times faster**, up to level 4 (first volume) or from 3 to 8 (second;
  too hard before). Twenty, with Polish titles of our own; 170 of them in the 53 buildings round the start. Reading takes 20 seconds, standing still, and the book stays.
- **D59, 19 Dec 2026. Whoever comes after you starts anew**; `kept_by_the_next` can give them a share. Every skill has its own speed.
- **D60, 19 Dec 2026. Jobs and traits** (Tom: "Jobs and traits"), chosen before each life: 13 jobs with skills to start with, 16 good and
  18 bad traits. Good ones cost points, bad ones give them; below nothing you can't begin. Only what changes something today: no
  smokers without cigarettes, no short sight without glasses. No job that tells the year or the politics. `choose_job_and_traits`
  switches it off.
- **D61, 19 Dec 2026. Everybody has a name and their own looks**, from one number kept with the life and then with the body: the next one
  "searches Andrzej", and whoever rises does so in their own clothes. Surnames are ones that don't change with gender.
- **D62, 19 Dec 2026. Baltic Drive's water, waves and all** (Tom: "can we use water shaders like in baltic drive?"). We had its shader but
  never ran its waves, and it took our far-off, parallel view for 95 m of depth: a dark sheet. `tools/borrow.py` now turns our copy to
  our kind of eye: depth along the view, what's near is near the player, no white caps in a breeze, foam rafts only on rapids, ripples
  that catch some sky light, and never quite still. The waves are computed only within about 60 m of water: some 0.1 ms a frame.
- **D63, 19 Dec 2026. Test windows don't take the keyboard**: Tom's typing once opened a menu inside a measurement.
- **D64, 19 Dec 2026. The checks make room for Tom**: two games at a time instead of four, and none starts while somebody plays. Four of
  them had 9.3 of the graphics card's 10 GB, and his own game showed a grey screen; alone, with his save, it started fine.
- **D65, 20 Dec 2026. Roadworks' roads in the game, as a test** (Tom: "can we try, as a test, to use Roadworks in Mist?"), in two places
  of 1.6 by 1.6 km: round the start (Czerniaków) and the centre of Warsaw. Everywhere else the old roads stay. The Tab menu switches
  between new and old, so that they can be compared on the spot; `--old` does it for tests.
  - **Roads from whole lines.** `game/Data/roads/*.recipe.json` are made from OpenStreetMap itself, not from Baltic Drive's map file,
    which has them cut at every junction. They lie on the same lines, so the levelled ground fits.
  - **Baltic Drive isn't touched.** Four of its files are compiled from copies that `tools/borrow.py` makes with a few lines changed
    (CODE there): old road pieces and junctions stay away where a new surface lies, the ground sinks under it, posts step off the
    carriageway, scattered trees keep clear. If a line it changes is gone, it stops and says so.
  - **The look is the old road shader's**, with a flag for our surfaces: slabs along the street, finer and rarer cracks, red cycle
    lanes. Grass in medians is drawn by the ground's own shader.
  - **Built once, then kept** in `user://roads`: 14 and 18 s the first time, about 1 s after. Most of a minute went into asking for the
    ground's height 11 million times; it is now measured once at every metre.
- **D66, 20 Dec 2026. Bridges and tunnels stay Baltic Drive's for now**, at its heights; the new street is cut straight off where they
  begin. Lanes that Roadworks leaves out (private drives) stay old ones too. (Bridges since D67 ours; tunnels still not.)
- **D67, 20 Dec 2026. Trams and bridges from Roadworks** (0.3.1; Tom: "Trams and bridges"), and a third area: Powiśle, with most
  Poniatowskiego from end to end and Rondo Waszyngtona.
  - **Tracks** have a bed: gravel with sleepers, or paving on squares; kerbs, medians and lawns open for them. The rails are drawn
    only, nobody trips over them. Wires and their poles stay Baltic Drive's.
  - **One bridge** where roads and tracks run side by side, on piers, instead of a deck each with the rails hanging between them.
  - **The map says how high.** A bridge takes its height from Baltic Drive's map, every metre, and the streets come up to it. The
    other way round (the bridge leaning to the ground) crumpled the road: right beside a bridge's start the ground is 7 m lower.
  - **Where a bridge begins it still lies on the ground**: there the ground makes room as under a street, and a lower road's pavement
    that climbs the bank under the deck is left out. Lamps and tram poles stand on the bridge.
- **D68, 20 Dec 2026. A bridge over your head opens round you**, as leaves do, or you couldn't see yourself under it. Old bridges too.
- **D69, 20 Dec 2026. The new roads all over Poland, made while you play** (Tom: "Go for all of Poland"). This replaces the three areas
  built as a whole and kept on disk (D65, D67).
  - **Pieces of 256 m**, the nearest first, ready to 400 m round you before you start and to 640 m while you walk. Built beforehand, the
    country would take far too much room; the street lines alone are one file of 439 MB (`map/poland.roads`, not in git).
  - **Neighbours meet because what a road looks like is local.** Each piece is built with every road that comes within 60 m, whole, and then
    trimmed to its square. In the middle of Warsaw pieces and one big build differ at 0.003 % of spots, none of it at the borders.
  - **One thing isn't local and is settled beforehand** (`tools/pack_roads`): whether the other half of a divided road runs beside it.
  - **Squares drawn as compound shapes** count too; holes in them are paved over.
  - **An old paved square or yard goes only where ours cover most of it.**
  - **Over a tunnel** a street or track is as high as the map has it: the "ground" there is the tunnel's floor.
  - **What it costs:** walking is as smooth as with the old roads, even at 9 m/s; travelling into a big city takes some 4 s instead of
    under one. Roadworks 0.4 made that possible (50 MB of garbage a piece instead of 1 GB), and the ground is measured once for all
    the pieces that share a spot. Our own code is now optimised in debug builds too.
- **D70, 20 Dec 2026. Test windows are moved off the screens by us** (`TestWindow.cs`), and told in Windows' own way never to take the
  keyboard. Godot's switch for that (D63) hid the open window, and Windows showed Tom a grey one in its place; and Godot no longer
  puts a window where `--position` asks if that is off every screen.
- **D71, 20 Dec 2026. Green outlines: cruel, but fair** (Tom's idea). Somebody whom your figure really sees, but a building or a bridge
  hides from the camera, gets a thin green line round them; you get a paler one when you're hidden. What the figure sees is judged
  from its own eyes, as the infected judge theirs: the way it faces (some 70 degrees to each side), nothing solid between (wire fences
  and railings don't count), and the light: 10 m by the moon, 24 m in its torch's light, 45 m under a burning street lamp, half that
  in thick mist. All of it is in the settings (`seeing`), and the outlines can be switched off there.
  - **How:** those outlined are also drawn, on a render layer of their own, into a second small picture without light or shadows, and
    the enlarging shader draws a line just outside them. 0.1 to 0.2 ms a frame, nothing when nobody is outlined.
  - **Not yet:** trees and the walls inside buildings hide nobody here; the floors above you, which aren't drawn, don't either.
- **D72, 20 Dec 2026. Indoors, the walls in front of you stand low, as in Project Zomboid** (Tom). Every wall on your storey that is
  nearer the camera than you are is cut 45 cm above the floor; those beside and behind you stand whole. Furniture is never cut
  (before, the open circle sliced a wardrobe as it sliced a wall). Doors stay, and windows stay as a faint pane, every fourth pixel,
  so you know where they are and still see through. The old circle that opens round you is in the look menu.
- **D73, 20 Dec 2026. Indoors, the other buildings in front of you are cut to your storey near you** (Tom chose this of three, after
  playing in a dense part of Warsaw: inside, surrounded by other houses, he saw nothing). In a patch of about 12 m round you, what
  stands between the camera and you higher than your storey is left out, walls and their rooms alike, with a dotted edge. Only
  while you're indoors; outside, D10 stands and nothing is cut. Shadows stay whole. The green outlines count that part as gone.
  Furniture and doors are never cut or faded on your storey, and they hide what's behind them (they are solid to sight already).
- **D74, 21 Dec 2026. You see what your figure sees, and remember what it has seen** (Tom, after a day of looking at how Project Zomboid
  does it). Never seen: black. Seen before: dimmed by half. In view now: as it is. Nobody who moves is shown out of view: they fade in half
  a second.
  - **Seeing** is judged from the figure's eyes (`Sight.cs`): some 80 degrees to each side and 3 m behind, up to the first wall or tall
    piece of furniture; wire fences, posts and tree trunks don't count. And there must be light: outdoors the moon is enough for 45 m,
    in a dark building only 3 m without the torch. A dark room stays black until the torch has been over it (Tom: "some rooms are
    black because lights are off").
  - **Roofs, upper floors and treetops** show outdoors wherever they stand; indoors they don't.
  - **Memory** is kept in half-metre squares by storey, in `seen.bin` beside the save. Whoever comes after you has seen nothing.
  - **Cost:** 0.2 ms a frame. All of it is in the settings (`seeing`).
- **D75, 21 Dec 2026. A building that hides you opens as a whole**, roof and walls, down to the ground, outdoors too (`Openings.cs`; as in
  Project Zomboid). What you haven't seen of its rooms is black, so it gives nothing away. Houses that aren't in the way stay whole. This
  replaces the patch of D73, and D10 outdoors: Tom didn't want sliced buildings, and these aren't sliced, they're gone. The look menu has
  "Open only from indoors" for the old way.
- **D76, 21 Dec 2026. Indoors only the walls near you stand low** (8 m; before, all in front of you on the storey, D72), and furniture right
  in front of you is drawn with every other pixel, so that you're seen behind it. All other furniture stays solid.
- **D77, 21 Dec 2026. Sound, from two sides** (Tom's idea): Sage makes every sound in code (`SoundMaker.cs`), Tom records or generates better
  ones, and a recording with the same name takes over by itself (`game/Sounds/`, `docs/SOUND_SPEC.md`). Recordings stay out of git until we
  know that their licence allows publishing the files.
  - **You hear with your figure's ears.** Left on the screen is left. A wall or a floor in between takes away the brightness and half the
    strength; fences don't. Stairwells, churches and bathrooms echo, each in its way.
  - **What you hear is there.** A groan always belongs to somebody; that is what makes the dark (D74) fair. They are heard up to 32 m off
    (setting `hearing`), at most six at a time.
  - **Your steps are as loud to you as to them**, on asphalt, paving, grass, gravel, wood and tiles.
  - **Your body** is heard too: out of breath, and the heart when frightened or badly hurt.
  - **Not made up:** barking, a scream far off, crows. They wait for recordings. Doors and breaking glass wait until doors and glass do something.
  - **Tests are silent**; the sound test measures a recording of what would have come out.
- **D78, 21 Dec 2026. Buildings stand on level plots** (Tom was shut in: a slope came up through the floor of a backroom and blocked the
  door). Tecton sets a floor on the highest corner of the outline; between the corners the land could be higher. Now the ground is lowered
  under a building to just below its floor, and for 2.5 m round it to its highest corner; further out it rises again (`Plots.cs`). Roads keep
  their height, courtyards are outdoors. `--plots` looks for the biggest humps round six places and measures them.
- **D79, 21 Dec 2026. Tom's first recordings are in** (ElevenLabs): the infected, your voice, blows. `tools/cut_sounds.py` cuts and
  levels them. Until there are takes of infected women attacking, hurt and dying, his are used, a sixth higher.

## Open

- **Roadworks, not there yet:** tunnels (still the old ones), tram stops and switches; where trams cross a road tunnel (Katowice, the Rondo) they can still dip under its lid, as with the old roads; car parks still have the map's coarse grey patches round them.

- **The title:** "Rotland" was Tom's idea, but a zombie survival game of that name is announced on Steam for 2027. Taken.

- **Wounds, not there yet:** clothes that protect, broken bones, stitches, glass, washing bandages, seeing the wounds on the figure.
- **Infected, not there yet:** the weapon isn't seen in your hand, they make no sound, none start indoors, nothing in their pockets.

- **Not there yet:** cooking (dry rice is refused until then; a cooker only boils water), tin openers, village wells (Baltic Drive
  adds its own where the map has none), boiling on a fire outdoors.

- **A newer Tecton can rename or move furniture.** What was searched is remembered by the piece's name, so moving the pin could
  fill searched wardrobes again. Fine for now; needs an answer before anybody has a save they care about.


- **A Godot C# hiccup while the trees load**, now and then: "Handle is not initialized" in Baltic Drive's `TreeCatalog.PartsOf`
  (`Resource.Duplicate` racing the garbage collector, a cousin of Baltic Drive's D145). Nothing looked wrong after it. It's
  Baltic Drive's file: theirs to fix.

- **Street names.** Baltic Drive's built map of Poland has none on its roads (0 of 1,244 in the square round the start), though
  45 % of the buildings there carry an address. The map screen shows names as soon as the data has them.
- When it is set, the final engine, the number of players, the title.
