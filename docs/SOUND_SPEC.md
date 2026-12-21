# Sounds: what we need

Every sound has a name. Sage's generated version plays until there is a recording with that name; then the recording plays. So nothing
waits for anything, and any sound can be swapped later. (Baltic Drive works the same way, D53.) The generated versions have been
in the game since 21 December 2026, made by `game/Game/SoundMaker.cs`.

## How to deliver

- **Where:** `Inbox/Sounds/`, named as below. Sage trims them, evens out the loudness and puts them in the game.
  To hear one at once, put it straight into `game/Sounds/` (WAV, OGG or MP3) and start the game.
- **Variants:** `infected_groan_1`, `infected_groan_2` ... The same sound three times in a row is what gives a game away, so several short takes
  are worth more than one perfect one.
- **Format:** WAV if it's offered, else MP3. Best quality.
- **Dry and close:** no echo, no music, no background. The game adds distance, walls and rooms itself.
- **Loops:** switch looping on if the generator has it, 10 to 20 seconds.
- **One thing per file:** if a take has three groans with pauses, that's fine: Sage cuts it up.

## Tom makes: first batch

These change the game the most. The infected come first: they are only shown when you look at them, so you have to hear them.

| Name | Takes | Length | Prompt |
|---|---|---|---|
| `infected_idle` | 6 | 2-4 s | Sick man breathing slowly and wetly through his mouth, low tired moan, close microphone, dry, no echo, no music |
| `infected_idle_w` | 4 | 2-4 s | Sick woman breathing slowly and wetly, faint tired moan, close microphone, dry, no echo, no music |
| `infected_notice` | 4 | 1-2 s | Hoarse man suddenly gasps and growls, startled, rising, human and not a monster, close, dry, no echo |
| `infected_notice_w` | 3 | 1-2 s | Hoarse woman suddenly gasps and growls, startled, rising, human and not a monster, close, dry, no echo |
| `infected_chase` | 6 | 2-3 s | Hoarse man groaning with effort while stumbling forward, hungry, ragged breath, close, dry, no echo, no music |
| `infected_chase_w` | 4 | 2-3 s | Hoarse woman groaning with effort while stumbling forward, hungry, ragged breath, close, dry, no echo |
| `infected_attack` (and `_w`) | 5 | about 1 s | Hoarse man (woman) lunges with a short raspy snarl and a snap of teeth, close, dry, no echo |
| `infected_hurt` (and `_w`) | 5 | under 1 s | Sick man (woman) grunts when hit in the chest, short, hoarse, no scream, close, dry |
| `infected_die` (and `_w`) | 4 | 1-2 s | Sick man's (woman's) last long wheezing breath, fading out, close, dry, no echo |
| `infected_shuffle` | 6 | 2 s | Slow dragging footsteps of worn shoes on pavement, one foot scraping, no voice, close, dry |
| `you_hurt_m`, `you_hurt_f` | 4 each | under 1 s | Man (woman) grunts in pain through clenched teeth, short, restrained, close, dry, no echo |
| `you_breath_m`, `you_breath_f` | 2 each | 10 s loop | Man (woman) out of breath after running, breathing heavily through the mouth, steady, close, dry, seamless loop |
| `hit_blunt` | 5 | under 1 s | Hammer hits a body through a thick coat, dull heavy thud, no voice, close, dry |
| `hit_sharp` | 4 | under 1 s | Knife stabs through cloth, short wet thud, no voice, close, dry |
| `body_fall` | 4 | about 1 s | Limp body in heavy clothes collapses on pavement, cloth and dull thud, no voice, close, dry |

## Tom makes: second batch

| Name | Takes | Length | Prompt |
|---|---|---|---|
| `step_asphalt`, `step_paving`, `step_grass`, `step_gravel`, `step_wood`, `step_tiles` | 8 each | single steps | Single footsteps of leather boots walking slowly on dry asphalt (concrete slabs, wet grass, gravel, old wooden floor, stairwell tiles), clear gap between steps, no voice, close, dry |
| `search_furniture` | 4 | 3 s | Hands quickly searching a kitchen cupboard, tins, paper and glass moved about, wooden door creaks, no voice, close, dry |
| `search_clothes` | 3 | 3 s | Hands searching the pockets of a heavy coat, cloth rustling, a zip, small metal objects, no voice, close, dry |
| `door_open` | 3 | 1-2 s | Old heavy stairwell door opens slowly, hinges creak, close, dry |
| `eat_tin`, `eat_dry` | 3 each | 3 s | Eating cold food from a tin with a spoon (eating a dry cracker), metal scrapes, chewing, close, dry |
| `drink` | 3 | 2-3 s | Drinking water from a plastic bottle in several big gulps, bottle crackles, close, dry |
| `bandage` | 2 | 3 s | Tearing cloth and wrapping a bandage tightly round an arm, close, dry |
| `climb_fence` | 3 | 1-2 s | Climbing over a chain-link fence, wire rattles, boots scrape, landing, no voice, close, dry |
| `glass_break` | 3 | 1-2 s | Window pane breaks, pieces fall on a hard floor, close, dry |
| `far_dog`, `far_scream`, `far_metal` | 3 each | 3-5 s | Lonely dog barking far away at night (single human scream far away; metal gate slamming far away), quiet, outdoors, no music |
| `crows` | 2 | 5 s | Three or four crows calling from bare trees, outdoors, no other birds, no music |

Not needed yet: `door_open` (no door in the game opens or shuts) and `glass_break` (nothing breaks). `far_dog`, `far_scream` and `crows` are
heard only once there are recordings of them; Sage's made-up ones would fool nobody.

"Far" sounds are the exception to "dry": there the distance belongs in the recording.

## Sage makes

Steady and technical sounds, made in code, so they can change all the time without repeating:

- wind, stronger between high blocks and duller indoors; the hush when mist comes in
- street lamps humming, and buzzing when they flicker
- taps, boiling, the river's edge; later dripping and rain
- your heartbeat when you're frightened or badly hurt, and a ringing after a blow to the head
- the torch's click, the backpack, buttons and warnings of the interface
- a first, rough version of everything in Tom's lists

And what makes them belong to the place:

- somebody behind a wall sounds muffled, and left on the screen is left in your ears
- rooms, stairwells and the street each have their own echo
- what you hear is what's there: a groan always belongs to somebody

## To settle

- Whether the recordings may lie in our public repository as files. Until Tom has looked at what his licence says about that, they stay out
  of git, like the art we borrow.
- Voices speak no words. Whether somebody ever speaks, and in which language, is Tom's to decide.
