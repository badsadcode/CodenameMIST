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

## Open

- **Street names.** Baltic Drive's built map of Poland has none on its roads (0 of 1,244 in the square round the start), though
  45 % of the buildings there carry an address. The map screen shows names as soon as the data has them.
- When it is set, the final engine, the number of players, the title.
