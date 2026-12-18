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

## Open

- **How buildings open for the camera.** Tom dislikes the big hatched slice of a cut building. For later. Ideas: cut only the
  building that truly hides you; fade it instead of slicing it; and once there are interiors, show the rooms there.
- When it is set, the final engine, the number of players, the title.
