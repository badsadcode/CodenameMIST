# Survival: where it is going

Tom, 19 December 2026: as close to Project Zomboid as possible, and as deep: survival, traits, skills, infection. And one settings file
(JSON or similar) to configure the game, and later the server, as he wants.

We follow how its mechanics work. Names, texts, pictures, sounds and code are our own.

## Rules for everything built from now on
- **No rule's number lives only in the code.** Each is a setting with a name, a default, limits and a line saying what it does.
- Two kinds, kept apart: the **world** (how hard, how much, how fast: part of a save) and the **server** (who may join, ports,
  passwords: never part of a save, never in git).
- A world remembers its settings. A setting a newer game adds gets its default; one it doesn't know is kept and reported.

## What there is, and what becomes a setting
| Now | Where |
|---|---|
| Hunger, thirst, health, healing | `Body.cs` |
| How fast food goes off, how much is found | Baltic Drive's `Sandbox` (already settings) |
| Backpack size, search time | `Stash.cs`, `PackScreen.cs` |
| Water left in the taps | `Stash.TapHeld` |
| How many infected, their pace, sight, hearing, strength | `Horde.cs`, `Infected.cs` |
| Weapons, shoving | `Fighting.cs` |

## Proposed order (not yet agreed)
1. **The settings file**, with everything above moved into it.
2. **Wounds and infection**: where you were hit; scratch, cut or bite; bleeding and bandages; the chance that each infects; fever,
   the end, and **getting up again** with the backpack on (Tom: yes).
3. **The state you're in**: tired, out of breath, carrying too much, afraid, ill, cold.
4. **Skills**, learnt by doing and from books.
5. **Who you are**: occupations and traits, bought with points, at the start.
6. **Living there**: cooking, carpentry and barricades, farming, fishing, electricity, cars.

Sound belongs early, whatever the order: the infected can't be heard yet.
