# Badoodles and interface art: what we need

**19 December 2026: all of it is drawn, by Spark with OpenAI ImageGen, and in the game** (badoodles, body, frames). This page says what is
what, for changes and additions. Not used yet: the "later" badoodles.

Badoodles are the small signs at the right edge of the screen. They appear only when something is wrong and get redder as it gets worse.

## Badoodles

- **Size:** 64 x 64 pixels, PNG, transparent background. Keep 6 pixels free on every side.
- **Colour:** plain white (shades of grey for detail are fine). The game tints it, so no colours and no background box.
- **Style:** one bold, simple shape. It's shown at about 30 x 30 pixels: if it doesn't read at that size, it's too detailed. Sharp pixels suit the
  game better than soft edges.
- **How many:** one picture per badoodle is enough. If you want the picture itself to get worse too, add `_1` to `_4`
  (`pain_1.png` mild to `pain_4.png` terrible); the game uses those when they exist.
- **Where:** `game/UI/Badoodles/`, named as below. Open the project in Godot once (or tell Sage) so that it imports them.

### In the game already

| File | Means | The four levels | Idea |
|---|---|---|---|
| `health.png` | Health | Unwell, Weak, In a bad way, Barely standing | cross or heart |
| `bleeding.png` | Bleeding | shown from level 3 | drops of blood |
| `pain.png` | Pain | It hurts, Pain, Great pain, Agony | bolt, or a wincing face |
| `fever.png` | Fever: a dirty wound, or the infection | Queasy, Feverish, High fever, Burning up | thermometer, or a green face |
| `water.png` | Thirst | A bit thirsty, Thirsty, Parched, Dying of thirst | drop or empty glass |
| `food.png` | Hunger | Peckish, Hungry, Very hungry, Starving | tin, or a rumbling stomach |

`health`, `water` and `food` are also used for the small bars in the backpack.

### Also in the game

| File | Means | Idea |
|---|---|---|
| `tired.png` | Needs sleep | heavy eyelids, moon |
| `breath.png` | Out of breath | lungs, or puffing cheeks |
| `load.png` | Carrying too much | bent figure under a sack, weight |
| `fear.png` | Panic | wide eyes |
| `cold.png` | Cold | snowflake, shivering figure |
| `hot.png` | Too hot | sun, sweat |
| `wet.png` | Wet | rain cloud, dripping sleeve |

### Later, probably

| File | Means | Idea |
|---|---|---|
| `stress.png` | Stressed | scribble over a head |
| `bored.png` | Bored | half-closed eyes |
| `sad.png` | Unhappy | rain over a head |
| `drunk.png` | Drunk | tilted bottle with bubbles |
| `cough.png` | A cold | tissue, sneeze |
| `broken.png` | Broken bone | cracked bone |
| `full.png` | Well fed (a good one!) | pat on a round stomach |

## The body (wounds, H)

Now it's grey boxes. Wanted: one person from the front and one from the back, the same size, **160 x 320 pixels** each, white on
transparent, **each part a separate PNG of the full 160 x 320** so that they stack. The game colours each part by its wound.

Front: `head, neck, chest, belly, left_arm, right_arm, left_hand, right_hand, left_leg, right_leg`. Back: `back`, and an outline of the rest.
The person's left is on **your right** in the front view. Folder: `game/UI/Body/`.

## Windows, buttons, squares

These are stretched to any size, so the corners stay and the middle repeats or stretches. Nothing with text in it: the game writes it.

| File (`game/UI/Frames/`) | Size | Corners | What |
|---|---|---|---|
| `panel.png` | 96 x 96 | 24 | the window behind the backpack and wounds, dark, slightly see-through |
| `slot.png` | 88 x 88 | - | one square of the backpack (shown at 44 x 44) |
| `slot_over.png` | 88 x 88 | - | the same, under the mouse |
| `button.png`, `button_over.png`, `button_down.png` | 96 x 48 | 16 | buttons |
| `tab.png`, `tab_on.png` | 96 x 48 | 16 | the tabs when several things are in reach |
| `bar.png`, `bar_fill.png` | 128 x 16 | 6 | a bar and what fills it (fill in white) |
| `sign.png` | 64 x 64 | 12 | the box behind a badoodle, in white or grey |
| `cross.png` | 48 x 48 | - | a grave on the map, white |

## Colours the game uses now

| What | Colour |
|---|---|
| Window, square, edge | `#090F0D` at 94%, `#1A241F`, `#3D5245` |
| Text, highlight | `#E6EDD6`, `#D9F27A` |
| Badoodle levels 1 to 4 | `#DBE0B3`, `#F7CC61`, `#FA8F42`, `#F54D38` |
| Blood, festering | `#EB4233`, `#B8D95C` |

A different look is welcome: if the set has its own colours, send them along and the game will follow.

## Order that helps most

1. The six badoodles already in the game, then the seven next ones.
2. `panel`, `slot`, `button`.
3. The body.

Badoodles work as soon as they're in their folder. Frames and the body get connected when the first ones arrive. Please note who made them,
and that they may be public: the repository is.
