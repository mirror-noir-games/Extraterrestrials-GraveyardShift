# Extraterrestrials: Graveyard Shift

A top-down pixel-art swarm shooter about holding a dying frontier colony through ten nights. By day you run the colony; by night you defend it, shifting from marine to marine wherever the fight is worst.

Made by Mirror Noir Games in November 2026 for **[GitHub Game Off 2026](https://itch.io/jam/game-off-2026)**.

**Play it on itch.io:** https://mirrornoirgames.itch.io/extraterrestrials-graveyard (in the browser, or download for Windows or Linux)

![Night 10, a storm and the final horde](docs/media/storm_horde.png)

## The theme: SHIFT

The game is built around three kinds of shift:

1. **The graveyard shift.** Day and night are two games: run the colony by day, hold it until dawn by night.
2. **Work shifts.** Every day you choose whether your squad works the night or rests. Fatigue builds over the nights you work.
3. **Shifting between soldiers.** You control one of three marines at a time. When another one radios for help, press **Shift** to jump to them. The marines you leave keep fighting on their own.

## Features

- Ten nights against six kinds of alien that arrive one by one. The swarm learns your defences: it flanks, slips down alleys and goes round your turrets
- Fighting in the dark: flashlights, floodlights, flares and muzzle flashes under a changing moon, with rain, fog and thunderstorms
- A day shift for spending the colonists' wages: weapons, upgrades, turrets, repairs, healing and new recruits
- A voiced story, "The Cold Store", with a bribe you can take or refuse and two endings
- Local split-screen co-op: a second player can join at any time
- Keyboard and mouse or gamepad, fully rebindable; Easy, Normal and Hard; an endless shift after the campaign and local high scores

## Controls

| | Keyboard and mouse | Gamepad |
|---|---|---|
| Move / aim | W A S D / mouse | Left stick / right stick |
| Fire / special | Left click / right click | RT / LT |
| Reload / swap weapon | R / Q | X / Y |
| Dive roll / shove | Space / F | A / R3 |
| Throw a flare | G | B |
| Switch marine | Shift (to the one calling), 1–3 | LB / RB |
| Squad orders | C | D-pad up |
| Pause | Esc | Start |
| Player 2 | J to join, hold to leave | Start to join, hold Back to leave |

## Opening the project

- **Unity 6000.6.8f1** with the Universal Render Pipeline (2D). Git LFS is needed for the art and audio: `git lfs install` before you clone.
- The game is one scene, `Assets/Scenes/Night.unity`. It shows the title, the day shift and the night.
- Builds: *Tools → Graveyard Shift → Build → Linux / Windows / WebGL*.

### What isn't in this repository

Three bought assets aren't included, because their licences don't allow redistribution. The project still compiles without them (the code that uses them sits behind `#if` defines set at import), but it isn't the full game:

| Asset | Used for | Without it |
|---|---|---|
| TopDown Weather System by SemaPyrus (Unity Asset Store) | Rain, fog, wind and thunder | The weather prefabs in the scene are missing; no weather |
| [A* Pathfinding Project](https://arongranberg.com/astar/) (free 4.2.17) by Aron Granberg | Alien pathfinding | Aliens use the game's own flow fields instead |
| PostApo Lands [SET1](https://szadiart.itch.io/postapo-lands-set1) and [SET2](https://szadiart.itch.io/postapo-lands-set2) by Szadi art. | Ground tiles and some props | The ground is blank; rebuild the scene (*Tools → Graveyard Shift → Night Scene*) to get placeholder tiles |

If you own them: import the weather asset into `Assets/SemaPyrus/` and A* into `Assets/AstarPathfindingProject/` (the `#if` defines switch on by themselves), and copy the PNGs from the packs' `16x16/_PNG/` folders into `Assets/Art/ThirdParty/PALands_Set1/` and `PALands_Set2/` (the committed `.meta` files keep the slicing), then rebuild the scene. The game uses a few local fixes to the weather asset that aren't included, so it may not behave exactly as in the builds.

**The music, sound effects and voices aren't included** (only their `.meta` files): the ElevenLabs terms allow them inside the game, not as files of their own. A clone plays silent; the builds on itch.io have the full sound.

The raw art and audio candidates (every version generated, not only the ones picked) aren't included either, so the scripts in `Tools/` that read them (`Tools/Art/clean_sprites.py`, `Tools/Audio/radio_filter.py` and a few more) won't run as they are. Everything else the game uses is in `Assets/`.

## How it was made (AI use)

- **Code and much of the writing:** made together with Claude (Anthropic) in Claude Code. I directed, chose and playtested every build. [`CLAUDE.md`](CLAUDE.md) has short notes for working on the project with Claude Code.
- **Characters, aliens, buildings, effects, story pictures and interface art:** generated with [PixelLab](https://pixellab.ai) and cleaned up by script (`Tools/Art/`).
- **Music, sound effects and voices:** generated with [ElevenLabs](https://elevenlabs.io) (prompts in `Tools/Audio/`; the files are in the builds only).
- **Not AI-made:** the ground tiles and some props (PostApo Lands by Szadi art.) and the fonts.

The design is in [docs/DESIGN.md](docs/DESIGN.md) and the art rules in [docs/ART_STYLE.md](docs/ART_STYLE.md). Full credits are in [CREDITS.md](CREDITS.md).

## Licence

- **Code** (the C# in `Assets/Scripts/`, the scripts in `Tools/`, the shaders and the web page template): [GNU General Public License v3.0](LICENSE).
- **Art, audio, music, voices, story text and pictures** are **not** under the GPL: all rights reserved. The art and pictures are here so the project opens and builds; please don't reuse them. The audio isn't here at all (see above).
- **The story and dialogue text inside the code and tool files** (the story in `Assets/Scripts/Game/Campaign/Story.cs` and the voice lines in `Tools/Audio/voices.json`) is all rights reserved too, not GPL.
- **Fonts:** SIL Open Font License 1.1 (`Assets/Resources/Fonts/`).
- **Bought assets** (not in this repository): under their own licences, see above.
