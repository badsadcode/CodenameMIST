# Survival: where it is going

Tom, 19 December 2026: as close to Project Zomboid as possible, and as deep: survival, traits, skills, infection. And one settings file
(JSON or similar) to configure the game, and later the server, as he wants.

We follow how its mechanics work. Names, texts, pictures, sounds and code are our own.

## Rules for everything built from now on
- **No rule's number lives only in the code.** Each is a setting with a name, a default, limits and a line saying what it does.
- Two kinds, kept apart: the **world** (how hard, how much, how fast: part of a save) and the **server** (who may join, ports,
  passwords: never part of a save, never in git).
- A world remembers its settings.

## The settings file (built)
`sandbox.json`, beside the save (`%APPDATA%/CodenameMIST/`). `Rules.cs` is the one list: a line there gives a setting its place in the
file, its explanation and its limits. The game writes the file, adds what a newer version brings, keeps what it doesn't know, and reads
it again whenever it's saved. A setting is added together with the thing it sets, never before.

## The taste to aim for
Tom showed the settings of the Zomboid server he runs. What they say about the game he likes (a compass, not our defaults):
- **Very little to find**, and more of it where the infected are many. Skill books are the exception: ten times as common as the rest.
- **No water or power from the first day.** Cold and dry. Nature grows back very slowly.
- **Many infected, quick shufflers, no sprinters**, with sharp eyes and ears, long memories, opening some doors, drawn by far-off
  sounds. The killed don't come back, but the rest move into empty places.
- **Infection by blood and spit**, two to three days to the end, up again at once. Wounds are serious, dirty wounds very serious.
- **Houses locked, alarms common.**
- **No waiting**: everything done by hand goes twice as fast, reading is nearly instant, crops grow eight times faster. Danger should
  take the time, not progress bars.
- **Together**: up to 16; players can hurt each other only if they choose to; houses can be claimed but not made safe from thieves;
  groups; voice heard by distance; no need to sleep. (How many players *this* game has is still Tom's to decide.)

## Proposed order
1. ~~The settings file~~ (done)
2. ~~Wounds and infection, and getting up again~~ (done: D46 to D49)
3. ~~The state you're in~~ (done: D52 to D55; weather, and clothes that keep you warm or dry, are still to come)
4. ~~Skills~~ (done: D57 to D59; a new one comes with whatever it's for)
5. ~~Who you are~~ (done: D60, D61; new jobs and traits come with new things to be good at)
6. **Living there**: locks and alarms, cooking, carpentry and barricades, farming, fishing, electricity, cars.
7. **Together**: the server and its own settings file (who may join, passwords, backups, claimed houses, groups, voice).

Sound belongs early, whatever the order: the infected can't be heard yet.
