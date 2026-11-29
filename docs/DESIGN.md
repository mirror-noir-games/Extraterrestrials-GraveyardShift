# Extraterrestrials: Graveyard Shift — design

How the game works. Tuning lives in `Assets/Data/` (`CampaignSettings.asset`, `NightPacing.asset`, the `AlienData` and `WeaponData` assets, `Traits.asset`); the values below are the current ones.

## Concept

A top-down 16px pixel-art swarm shooter. You lead a squad of marines through a 10-night campaign on an overrun frontier colony.

- **Universe:** a side story in the Extraterrestrials universe, with only loose links. It doesn't have to match the main game's canon.
- **Creatures:** this game's own designs. They're not canon for the main game.
- **Tone:** gritty, "used future" sci-fi horror in the spirit of the *Alien* films, but everything is original (see [Originality](#originality)).

## "Shift" means three things

1. **Day vs. night:** the day is for managing the colony, the night for combat.
2. **Work shifts:** each day you choose whether to work the night shift or rest.
3. **Switching soldiers:** at night you switch control to whichever marine radios for help.

## Campaign

- **Length:** 10 nights. Survive to the evacuation after night 10. The score or rating is the number of colonists evacuated.
- **Played nights:** you choose each day whether to work. A typical run plays about 5–7 of the 10 nights. The game pushes you to keep going and rest only when you have to.
- **Off-nights:** settled automatically from squad strength, defenses and that night's threat. They always go a bit worse than if you'd been there, and the result is shown as a morning report ("Night 6: east barricade lost, Pvt. Okafor wounded, 60 ammo used"). Before an off-night you still decide who's on watch and where the turrets go.
- **Fatigue:** builds each night you work, causing aim sway, slower reloads and visual effects (blurred edges, screen shake). At the maximum you collapse and are forced to rest. Shop items (stims, coffee) reduce fatigue. The last night (night 10, before the evacuation) can't be rested: everyone works it, exhausted or not. On the endless shift resting works as usual.
- **Losing:** the colonist shelter falls or every marine is dead. Losing the generator blacks out the colony instead (see *Generator* under [Light, dark and weather](#light-dark-and-weather)).
- **Saving:** autosave at the start of each day, with Continue on the main menu (PlayerPrefs, works in WebGL).
- **Endless mode:** after the evacuation the company offers a bonus ($1,500) to stay on: the same squad and colony keep going, night after night, until it falls. Once a campaign has been won, the title also offers "Endless shift": a fresh squad and colony starting at night 10 with $2,500 extra. Past night 10 the night-9 plan is used (night 10's on every 10th night) with 12% more aliens per extra night (spawn rate, and the cap on aliens alive up to 1.6×); rested nights scale the same way. A lost endless night says how many nights it held and the best (kept in PlayerPrefs); the day screen shows "ENDLESS SHIFT · BEST n".
- **Ending:** at the last dawn, three pictures with a caption each (the ship landing on the main street, the squad holding the ramp while the colonists board, the ship climbing away), over the evacuation music with the landing sound and a Colony control line; then the totals (colonists saved of the start, lost, taken and rescued, aliens killed, nights worked and rested, marines home and lost, difficulty); then the memorial (each fallen marine's portrait, rank, stripes and the night they fell, or "Every marine came home"); then the company's offer. Enter / (A) moves on.

### Night by night

One new thing to learn each night: a new alien comes each night from 2 to 6, the systems come next to the alien they go with, and the alien count climbs about 15-20% a night. The aliens column is about how many a won Normal night spawns; Easy has ×0.8 and Hard ×1.15 aliens; co-op plays one level easier (see [Local co-op](#local-co-op)). Length is real seconds at Normal and the in-game clock from sunset to sunrise.

| Night | Length | Aliens | Max alive | Waves | New aliens | New systems and gameplay |
|---|---|---|---|---|---|---|
| 1 | 180 s, 20:26-05:34 | 30 | 6 | 0 | Sprinter | Full moon, clear weather. Rested nights can't kill (nights 1-3). Rifle and shotgun for sale. |
| 2 | 187 s, 20:13-05:43 | 60 | 14 | 1 | Crawler (first-sighting hint) | Side tasks start: a supply drop for sure on this first night (40% after, rising). Full moon. Story beat "logs" the next morning. |
| 3 | 193 s, 20:02-05:51 | 115 | 25 | 1 | Bruiser (hint) | Machine gun for sale (from day 3, for the Bruisers). Fence breaches (1 section). Bad weather possible (25%). Moon 0.9. Quest step 1. Rested nights damage the generator and turrets. |
| 4 | 201 s, 19:49-06:01 | 160 | 40 | 2 | Grabber (hint, 1 a night) | Moon 0.6, so three free flares come before it. Weapon specials (upgrade II). Quest step 2. |
| 5 | 208 s, 19:37-06:09 | 240 | 55 | 2 | Drooler (hint) | Burrows (Crawlers dig). Flamethrower. Moon 0.55. |
| 6 | 214 s, 19:26-06:18 | 275 | 70 | 3 | Hopper (hint) | Quest step 3, the story power cut; random power cuts from here (first on night 6-8). Grabbers 2. Moon 0.35. 2 breakable fence sections. |
| 7 | 221 s, 19:13-06:27 | 305 | 90 | 3 | Bruiser escorts (4 Sprinters each) | First moonless night (hazard pay). Flanking waves (cunning 0.55 ≥ 0.5). Bruisers ×0.8 from here. Quest step 4. |
| 8 | 229 s, 19:01-06:37 | 330 | 92 | 3 | escorts 5 | Probing waves (cunning 0.65 ≥ 0.6). Moon 0.3. Last night for the first power cut. |
| 9 | 236 s, 18:49-06:46 | 425 | 110 | 4 | escorts 6 | Aliens avoid danger: turrets and the squad's fire (cunning 0.8 ≥ 0.7). Weather and side tasks at their 60% top. Grabbers 3. 3 breakable sections. Moon 0.2. |
| 10 | 243 s, 18:37-06:57 | 420 | 120 | 3, then the horde from 68% of the night (about 03:00), ×1.05, at most 120 alive | escorts 7 | No moon. Can't be rested. Quest step 5 "Hold the mast". A second power cut is possible (50%, from two nights after the first). Evacuation at dawn. |

Bad weather (rain 45%, fog 35%, storm 20%) climbs from night 3 to night 9 (25% → 60%), side tasks from night 2 (40% → 60%); alien cunning from 0 to 1. Money: $6 per colonist and $2 per kill each morning. Endless nights use night 9's entry, and night 10's on every 10th night, with the endless growth on top.

### Story: The Cold Store

- **Premise:** the colony's power is being drawn, every night after midnight, to a hidden refrigerated store under the mine head, where the company liaison keeps live creatures caught from the shaft for a buyer. The company knew what was in the ridge before it was drilled. The chief engineer notices the missing power and asks the squad to help find where it goes.
- **Characters (voiced, ElevenLabs):** **Rosa Ilić**, chief engineer (in her fifties, dry, tired, practical; a low, steady voice with a light Eastern European accent; 27 lines) and **Garrett Shale**, company liaison (in his forties, smooth, polite, lying; 8 lines). Colony control stays the routine radio.
- **Beats:** before day 1 (after the seven intro lines) and on the mornings after story events, after the morning report and before the day screen. Each is one picture in the ending pictures' style (story art, so not top-down; `Assets/Resources/Story/`) and the characters' voiced lines with subtitles. No captions. Day lines are clean audio, night lines sound like radio. Enter / (A) or Esc / Start skips a line (the pause menu doesn't open over the beats). Beats still queued when the game was closed on the night report play on Continue. A new campaign plays the seven intro lines, Shale's arrival, then How to play.
- **Quest:** five one-off night tasks, at most one a night, each replacing that night's random side task and shown in the same task panel (titled THE COLD STORE) until it is done or the night ends. Only the marine you control does them. Steps 1, 2 and 4 start at a random 25–50% of the night like side tasks, and Ilić's start line plays at that moment, not before. The day screen shows the current step and its last night in amber on its own line above last night's report ("QUEST: Trace the drain, by night 5").
  1. **Trace the drain** (night 3, by night 5): 4 s with a meter at each breaker box (NE and SW).
  2. **Ilić's cutter** (after 1, by night 7): carry her tool case from the south warehouse to the generator.
  3. **Cut the feed** (night 6 on, after 2, by night 8): the story power cut. While this step waits, the first played night from 6 gets the cut, replacing the random one (the random second cut can still come after the quest is done or failed). Ilić says to leave the breaker and Shale says to reset it. Instead of the breaker, stand 10 s at the cold store hatch by the mine head and the power comes back at once; if it comes back first (breaker or 60 s), the step is retried.
  4. **The data core** (after 3 and Shale's offer, by night 9): carry it from the hatch to the comms building.
  5. **Hold the mast** (night 10): a transmitter mast on the open ground right of the generator uploads all night; aliens attack it as a structure (600 health), and it must stand at dawn. The panel shows the upload's percentage and the mast's health; at 0 it becomes its wreck. No retry.
- **Carried items:** the tool case and the data core have a cold blue glow and are dropped like the supply crate.
- **Defending the mast:** AI marines defend it like the generator: a hit on it sounds the alarm, a marine on a quiet gate goes when nobody is near it, and one leaves even a busy gate when it's below 75% or has a Bruiser at it; the helper goes back once it's quiet or the mast has fallen. The marine who goes says "Mast's under attack, moving!" or "They're on the mast. I've got it."
- **Power cuts and the story:** while step 3 is still to come the random power cuts don't happen, and none comes the night after the story's.
- **Missed and failed steps:** a step due on a rested night, or failed on a played one, comes back on the next played night until its last night. The quest fails when a last night passes, when the mast falls on night 10, or when Shale's bribe is taken.
- **The bribe:** the morning after the cold store is found, Shale offers $300 to forget it. The offer beat ends with two buttons, "Take the $300 (the quest ends)" and "Refuse", and Shale's reply. Refuse is picked first, and neither button takes a press for 0.6 s, so skipping through the lines can't take it. A taken bribe is noted in the morning report.
- **Quest lost:** lost at step 1 or 2, before the store was found, Ilić watches a frosted container wheeled away ("That's it, then..."); lost at step 3 or 4, the hatch is welded shut under a company seal with her cutter left beside it ("He's welded it shut. Everything we found is under a ton of steel now.").
- **The hatch:** a 3×3-cell concrete pad over the store: a heavy hatch with a locking wheel, a compressor grille and the power cable from the mine head. It has three looks: plain and closed while the quest is before step 3 (an ordinary service hatch), and again once the quest is lost; frosted from step 3 on; open from the moment the data core is picked up, and after the store is exposed. Frosted and open add a cold blue light. Without the story (endless) it stays plain.
- **Map:** the hatch is east of the mine head by the south-east machinery, on open ground between two crate stacks (cells 104,10 to 106,12; it blocks its cells like a crate stack, and the data core lies just north of it). The tool case lies in front of the south warehouse (91,14). The mast stands on the open ground right of the generator (68,36 to 69,37, halfway between it and the building east of it, four free cells each side, blocking), shown only on night 10.
- **Endings:** a fourth picture after the three ending pictures. Full: Shale taken aboard in cuffs, the cold store burning, with Ilić's line. Lesser: a frosted container loaded into the hold as "ore samples", with Shale's line. The totals add "Cold store: Exposed / Covered up"; the full ending is worth +1500 points. No balance change.
- **Modes:** the same in co-op. Off in endless mode (where side tasks go on as usual) and when the AI plays the squad.

## Day shift

The day shift is menus plus a top-down map overview. There's no base to walk around. Buying or repairing keeps the selection on that row. Rest tonight is a framed amber button, with a gap above Start night shift so the two aren't pressed by mistake.

- **Status:** surviving colonists, where the damage is, and an overall colony integrity percentage.
- **Shop:** one currency, earned by colonists working during the day. Fewer colonists means less money.
  - **Weapons:** buy weapons and their upgrade tiers.
  - **Ammo:** one shared pool, with each weapon using a different amount per shot.
  - **Defenses (Colony page):** turrets at **fixed build spots** on the map, upgrades for the shelter and generator, mending broken fence sections and filling burrows.
  - **Repairs (Colony page):** the shelter, the generator (rebuilt after a blackout) and the turrets.
  - **Squad page:** each marine's card (post, two weapons, traits), healing the squad, coffee and stims against fatigue, hiring replacements.
  - **Armory page:** ammo, flares, and the weapons with their upgrades.

## Night shift

- **Length:** from sunset to dawn. The aliens only come out in the dark, and winter is coming on: night 1 runs 20:26 to 05:34 (3:00 real time), night 10 18:37 to 06:57 (about 4:00). Each night's aliens are spread over its length. The times are a table in `CampaignSettings` (Sunset and dawn). Waves grow as the night goes on.
- **Darkness:** URP 2D lights. Each marine has a flashlight cone, the base has floodlights powered by the generator, and muzzle flashes and flames light up the area. Aliens are hard to see outside the light. Each night has its own moon, which may set partway through, the squad throws flares, and on one or two late nights the power is cut (see [Light, dark and weather](#light-dark-and-weather)).
- **Squad:** 3 marines, you included. The two you don't control hold their gate posts on AI: they pick targets by threat, help where the colony is hit, and take squad orders (Post, Guard shelter, Guard generator, Follow me, Hold here). You control one at a time.
- **Switching:** a marine under pressure radios for help, and the alarm plays from that direction. Switch with Shift (to the marine calling), 1, 2 or 3 (directly), or LB/RB on a gamepad. The camera moves to the new marine, and the one you left goes back to AI.
- **Deaths:** when the marine you control dies, you switch automatically to a survivor. Marines who die are gone for good.
- **Generator:** a structure that can be damaged. When it is, turrets run at half rate and the lights flicker or go out. At 0% it blows up and the colony is blacked out until it's rebuilt on the day shift.

## Squad

Each marine has a name, a portrait, one trait ("Steady aim", "Fast reload", "Panics when alone") and a few radio lines voiced with ElevenLabs. Marines who survive earn service stripes and promotions (see *Marines* under [Combat](#combat)).

## Weapons

| Weapon | Role | Tier 2 special |
|---|---|---|
| Rifle | All-rounder (starting weapon) | Grenade launcher |
| Shotgun | Crowd control at close range | Knockback rounds |
| Machine gun | Heavy sustained fire, high ammo use | Brace (hold Special: no moving, full rate at once and 1.4× faster, spread cut to 30%) plus piercing rounds: each bullet goes through 2 more aliens |
| Flamethrower | Short-range cone that lights and burns the area; uses the most ammo | Fire line (Special: a 4.5-cell strip of burning fuel on the ground for 6 s, up to a wall, setting alight every alien that crosses it; 40 rounds, 8 s cooldown) plus sticky fuel: hit aliens keep burning (12 damage a second for 3 s) |

- **Upgrades:** each weapon has 2 tiers. Tier 1 is a stat boost; tier 2 is the special above.
- **Loadouts:** every marine carries 2 weapons. When you switch to a marine you use their loadout.
- **Names:** the weapons and upgrades have plain names, which read clearly at this size.

## Aliens

These are original designs (see [Originality](#originality)). Internally (files, assets, code) the Sprinter, Grabber and Bruiser are `runner`, `snatcher` and `brute`.

| Type | Behaviour | What it pressures |
|---|---|---|
| Sprinter | Fast, weak, attacks in packs | Your aim |
| Crawler | Comes through vents and slips past defenses (from night 2) | Where you are on the map |
| Bruiser | Slow and tanky. Goes for the shelter, turrets and the generator (from night 3; Sprinter escorts from night 7) | Your defenses |
| Grabber | Ignores marines, carries a colonist off to a gate or vent (from night 4) | Where you are on the map |
| Drooler | Keeps its distance and spits acid that pools on the ground (from night 5) | Your footwork |
| Hopper | Crouches, flashes red, then jumps at a marine (from night 6) | Your timing (dive roll) |

Aliens get more cunning night by night: they spread over more routes, use alleys, go round turrets and the squad, and some waves flank (see *Routes* under [Aliens on the map](#aliens-on-the-map)).

Night 10 is a massive horde. There's no boss. Night 10 has its waves early, then from 68% of the night (about 03:00) the horde: the spawn rate climbs to its horde level (×1.05) and stays there until dawn, with at most 120 aliens out at once. "HOLD UNTIL DAWN" shows when it starts (`hordeFrom`, `horde`, `hordeMaxAlive` in `NightPacing.asset`).

## Map

One hand-built colony map with fixed marine posts, build spots and alien entry points (vents, the perimeter fence). Damage carries over between nights until repaired. Later nights open new entry points.

**Size and layout:** the map is **124×88 cells** (the colony 108×72 inside the fence, an 8-cell band of open ground outside it), about twice the view each way. A main street, 6 cells wide like the gates, joins all three gates: an east-west avenue with branches up to the north gate and down to the south gate, paved darker with a dashed centre line. Outside the fence it runs on from each gate to the edge of the map as a road with pale edge lines (no burrows or rocks on it). Narrower side lanes split the rest into blocks 15 cells tall, with big buildings in two rows facing both streets and gaps between them (barracks, workshops, mess halls, comms buildings, warehouses and machinery). Crate stacks, barrels and single crates stand against the walls, and seven burning barrels in open spots. The generator is in the middle of the map, just south of the avenue; the shelter is by the north street, with a mess hall, a tank and a spool left of it, above its turret square. Each turret spot stands in an open square so it can fire several ways: the gate turrets near their gates, the shelter turret west of the shelter, the yard turret across the avenue from the generator. Lamp posts stand in mirrored pairs on the pavement either side of a street with the arm over the road (at the gates, the two avenue junctions and three places along the avenue, where the post is turned a quarter). 15 spawn points and 12 breakable fence sections. The day map shows only the map, filling its box from side to side. Marines can't leave the colony: invisible barriers in the gates (layer `GateBarrier`, which only collides with marines) keep them in, while aliens still come through.

**Living colony:** the map moves and glows at night. Everything powered follows the generator (dims and stutters below its line, off when it's down), a power cut (all off) and a tripped breaker (off in that breaker's area) (`World/Ambient`).
- **Roofs:** lit windows and skylights (warm, about one building in ten dark, some flickering), blinking indicator lights, red beacons on antennas and dishes, and two spinning fans (the big warehouse fan and the generator's own).
- **Smoke:** faint wisps puffed now and then from chimneys and exhausts, drifting with the night's wind, and now and then steam from the vent grates. The generator's exhaust thickens and darkens as it's hurt and it sparks below its line; junction boxes spark too.
- **Pads and lamps:** amber chase lights round both landing pads, a windsock at each (flaps harder in rain and storms), moths at lit lamps (not in rain).
- **Props:** about 50 colony props against the buildings: tanks, gas racks, spools, charging posts, junction boxes, weather masts (the anemometer turns with the wind), hydroponics pods (green grow light), solar arrays, containers, pallets, a docked drone, scrubbers, heat exchangers (both with spinning fans), compactors, lockers and haulers; overhead cables across alleys. Each copy takes one of the art variants at random (fixed per spot). They stand against a wall, off the streets, with a free cell round and three straight out; they block like crate stacks, and none cuts off a walkable cell.
- **Light budget:** glows are unlit sprites; the only extra lights are the two grow lights (no shadows). The props cast no shadows (frame rate).
- **Sounds:** spark crackle, fan hum (big fans, winds down with them), vent hiss, windsock flutter (rain and storms). Ambient loops on the map (these, the fire barrels, the generator hum) are heard within a range of the marine you control and get louder as you walk up (all at volume 0.4 within 15 cells). Each alien's footsteps and skittering work the same way (volume 0.825, 15 cells, up to 4 at once), so you hear the ones near you rather than random ones anywhere on screen.

## Systems

### Screens and menus

- **Title** (`FrontEnd`): the Mirror Noir Games card at launch (silent), then Continue, New campaign (difficulty, the story intro, How to play), Endless shift once a campaign has been won, High scores, How to play, Settings, Credits and Quit (not on the web).
- **Pause menu** (Esc / Start), on the day shift, in the transitions and at night: Resume, Settings, Controls (How to play), Tour of this screen, Quit to title (asks first; the day's save stays).
- **Settings** (`GameSettings`, PlayerPrefs): master, music, effects and voice volume (all 100% by default), subtitles, window size (720p to 2160p as far as the monitor allows) or fullscreen (not on the web), aim helper, tutorial hints, colour-blind colours, screen shake, gamepad rumble, and **key bindings** (every Player action but moving, aiming and pause, for keyboard and mouse and for the gamepad, per player).
- **Teaching:** night 1 hints and one-off hints for the first help call, wave, empty magazine and each new alien (Settings → Tutorial hints); first-time guided tours of the day shift (8 steps) and the night HUD (6 steps, its own steps in split-screen co-op, seen apart: the co-op one shows on the first co-op night even after the solo one), once per player and replayable from the pause menu. Key names appear only in How to play, the tours and the help-call and orders hints, always as the player's current binding on the device they last used.
- **Screen:** the picture is 16:9 to 32:9 (`Letterbox`, `UiScale`); see [Art](#art).
- **Web build:** the page shows a GRAPHICS RESET box with a Reload button when the browser loses the WebGL context; the campaign carries on from the morning's save.

### Day shift screen

- **Layout:** a status bar across the top (DAY n and the nights to evac, money, ammo, colonists and fatigue in the status colours, the DARK hours and the moon, tonight's forecast), last night's report and the quest line under it, the map on the left (health tags on the shelter and generator; the selected row outlines what it changes), and on the right the Colony, Squad and Armory tabs (Q / E, LB / RB) over a scrolling list of rows, with Rest tonight and START NIGHT SHIFT always at the bottom. The mouse wheel scrolls the list, the selected row is kept in view with the keyboard or a gamepad, and "MORE ABOVE" / "MORE BELOW" strips show when rows are hidden. The hint line never takes clicks.
- **Prices:** a turret $150; repairs $40 per 200 health; Reinforced shelter and Shielded generator $300 each; a fence section $80; filling a burrow $100; heal the squad $60; coffee and stims $40 (−20 fatigue); a hire $150; ammo 500 for $60; flares 3 for $40 (12 at most); rebuilding a destroyed generator $200 plus the first repair step.
- **Building upgrades:** the Reinforced shelter has +600 health (1200 → 1800) and steel plating that takes 25% off every hit; the Shielded generator has +600 health and a backup battery, so turrets and lights keep full power down to 25% health (50% without it) and the turrets fire at half rate in a blackout.
- **Hard:** a 90 s day clock starts the night on its own.
- **Transitions:** at dusk the map grows out of its box while the clock runs to sunset and NIGHT SHIFT n fades in; at dawn the camera pulls back to the whole map, the clock runs into the morning and the report shows over it. Skippable with Enter / (A).

### Night HUD

- **Bottom row:** a squad card per marine (portrait with stripes, name, health bar, YOU / HELP! / KIA, the order or errand, a pulsing speaker while they talk), the colony status panel (NIGHT n, the clock, the bar to dawn, shelter and generator bars, amber below 60%, red below 30%, flashing while hit) and the weapon panel (the magazine as rounds, the rounds left, the shared ammo, the special and shove tags, flares).
- **Top:** toasts and radio subtitles at the centre, the side-task panel at the top right. Edge arrows for help calls, abductions, side tasks and who's talking (an amber arrow with the slot number for 2.5 s).
- **Warnings:** low ammo below 300 rounds (amber, then red with "!"), the help call toast with the switch keys, and the night's events (waves, breaches, burrows, COLONIST TAKEN!, POWER CUT!, THE MOON HAS SET).
- **Feedback:** screen shake for blasts, Bruiser blows and Hopper landings, rumble on the player's own pad, and a red flash at the screen edge on the side of the alien that hurt you.

### Combat

- **Shots** stop at the first alien, except the flamethrower (pierces 3), the machine gun's piercing rounds (+2) and the shotgun's pellets (1). Ranges: rifle 36 cells, machine gun 32, shotgun 12; the grenade launcher throws up to 12.6 cells (on a gamepad, hold LT to move the landing marker out). Hits are swept along each frame's step.
- **Specials** (upgrade II): the rifle's grenade launcher, the shotgun's knockback rounds, the machine gun's brace (hold Special) plus piercing rounds, the flamethrower's fire line (Special) plus sticky fuel. Grenades do 20% of their damage to the colony's buildings in reach (not the fence).
- **For sale:** rifle and shotgun from the start, the machine gun from day 3, specials from day 4, the flamethrower and its upgrades from day 5. One shared ammo pool.
- **Moves:** dive roll (Space / A, about 3 cells, mostly untouchable, 1.5 s apart, clears small props) and shove (F / R3: 8 damage, knockback and a 0.7 s stun to every alien within 1.5 cells, 4 s cooldown; Bruisers only stagger).
- **Marines:** 9 marines with their own portrait, look and voice; each new campaign and hire rolls one strength and about half a flaw. Veterancy: a service stripe for every 2 nights survived (played or rested), up to 3, each +5% health and 5% faster reloads, with promotions Pvt. → Cpl. → Sgt. → SSgt. A marine who dies falls face down with a pool of blood and is gone for good.
- **Turrets** at fixed build spots: 12 cells' range (about 9 in fog), lead their targets 20% of the way, sweep a search beam when idle.

### Squad AI and orders

- **Fighting:** AI marines pick targets by threat (a Grabber carrying a colonist, a Crawler digging, a Drooler or Hopper winding up, aliens at the buildings, a Bruiser at a building above all), lead their shots and spread their fire, keep a few cells away from aliens, step out of acid and roll from Hoppers and globs, swap to a short-range weapon up close, use the specials and shove crowds, and reload or swap sensibly. A marine on a quiet post chases a Grabber with a colonist or a digging Crawler.
- **Helping on Post:** when the shelter, the generator, a turret in danger or the story's mast is hit, or a squadmate calls for help, the nearest AI marine with no aliens at its gate goes (one per trouble spot) and walks back once it's quiet; a building in danger (below 75% or a Bruiser at it) is answered even from a busy gate. A gate whose turret stands frees its marine to patrol a long line halfway in.
- **Orders** (C / D-pad up; time runs at 25% while the menu is open, not in co-op): Post, Guard shelter, Guard generator (walk round the building at about 4.5 cells), Follow me, Hold here. Orders reset to Post each night; the marine answers on the radio.

### Aliens on the map

- **Targets:** with no marine in reach, Sprinters, Grabbers without a colonist, Droolers and Hoppers go for the nearer of the shelter and the generator; Crawlers for the shelter; Bruisers for the nearest structure, turning on a marine within 3 cells who deals them 200 damage in 4 s. Every alien but the Bruiser does a third of its damage to the shelter and the generator.
- **Bruiser escorts** (from night 7): a loose ring of Sprinters (4, one more a night, up to 8) that soaks up plain shots and opens in front at the target; the escorts become ordinary Sprinters when their Bruiser dies.
- **Grabbers** (from night 4): take a colonist from the shelter and run for an exit at least 15 cells away, at 60% speed; killing one frees the colonist.
- **Burrows** (from night 5): a quarter of the Crawlers stop inside the fence and dig for 6 s; a survivor opens a burrow that Sprinters and Crawlers come up out of. At most one new a night and 3 open, at least 12 cells from the shelter and generator; an explosion collapses one; filled on the day shift; rested nights can dig one too.
- **Fence breaches** (from night 3): 12 two-cell fence sections, a few breakable each night; Bruisers outside smash one (400 health) to get in, and it stays open until mended on the day shift.
- **Routes:** A* with per-alien costs scaled by the night's cunning (0 to 1): 8 route personalities a night, alley preferences per kind, crowding, avoiding turrets and the squad from cunning 0.7, and a plan per wave (Rush, Spread, Flank from 0.5, Probe from 0.6), with radio calls for flanks and probes. Aliens and AI marines slide round a corner, a crate or a lamp post in their way, and meet something head-on always going round the same side (one per walker); close to its target an alien still goes round a post, but not round the building it's attacking. A lamp post's foot closes its cell in the marines' flow fields.
- **Waves and dawn:** a wave starts with a distant call, MOVEMENT ON THE PERIMETER and a siren after the first; night 10's horde has a horn. At dawn the spawners stop and the night is won once the aliens left are dead, or after 30 s when they go back underground (the clock counts down in amber). Over those 30 s the sky starts to lighten: the light rises a third of the way to day and warms halfway to the orange dawn, and the Dawn transition carries on from there; sight in the dark stays as it was.

### Light, dark and weather

- **Lights:** each marine's flashlight cone, 24 floodlights powered by the generator (on breaker circuits), fires, flares, muzzle flashes (at most 8 lights) and lit windows. Shadows are always on (flashlights and floodlights, from buildings, crates, props' bases, turrets and marines); aliens have soft blob shadows and glowing eyes.
- **Moon:** a table per night (`CampaignSettings.moons`): the night's light is 0.16 under a full moon and 0.06 with none, fading when the moon sets; rain and storms cover it. With no moon (or a hidden one) AI marines and turrets see 85% as far, and a played night pays $25 hazard pay.
- **Flares** (G / B): burn 30 s, light a 10-cell circle, at most 5 at once; AI marines and turrets see normally inside one; aliens with nothing to fight within 14 cells are drawn to it. Three free ones come on the day before night 4.
- **Power cuts:** one random night of 6-8, and a 50% chance of one more later; every floodlight goes out, turrets drop to half rate and sight to 70%, spawns run at 60%. Standing 15 s at the generator resets the breaker (+$50); otherwise the power comes back after 60 s.
- **Generator:** damage dims and flickers the lights and slows the turrets; at 0 it explodes (every alien within 3 cells dies, marines there take 40), and the colony is blacked out until it's rebuilt on the day shift, with fires on the wreck. Not game over; −250 points.
- **Weather:** rolled each morning, from night 3 (25%, rising to 60% at night 9; rain 45%, fog 35%, storm 20%). Fog cuts sight and range to 75% for marines, turrets and aliens; rain and storms muffle alien sounds (40%) and help beeps (60%) and drop the wave warning; storms flash lightning over the map. Fog and storms make rested nights 25% worse. The weather covers the whole map.

### Side tasks

At most one a night from night 2 (40% of nights, rising to 60% by night 9), never on a rested night, starting at 25-50% of the night, each at one of two places; done by the marine you control (either player in co-op), guided by a green arrow and the task panel:

- **Supply drop:** carry the crate from the landing pad to the shelter (no shooting, 70% speed): +300 ammo and +$100.
- **Stranded colonists:** call out three colonists, who follow you in single file; each brought to the shelter joins the colony.
- **Lights out:** a breaker trips and its 8 lamps go dark; 6 s at the box resets it (+$50).

The power cut and the story's quest steps use the same panel.

### Local co-op

Player 2 joins with Start on a pad player 1 isn't using (or J on the keyboard, once player 1 has played with a pad), on the day shift or at night, and takes a free marine; they leave by holding Back (or J) for 2 s, from the pause menu, or by unplugging the pad. The screen is always split into fixed halves, each with its own squad card and weapon panel in its outer corner; the AI marine's card, the colony panel and the order menu sit in the middle. Player 1 is red and player 2 blue (crosshair, laser, a faint disc under the marine).

- **Difficulty:** while two players are in, the campaign's level plays on the table one step easier (`CampaignSettings.coopDifficulties`): co-op Easy 0.65× aliens, 0.65× alien damage, 1.2× income; co-op Normal is solo Easy (0.8 / 0.8 / 1.1); co-op Hard is solo Normal's numbers but keeps Hard's 90 s day clock. It follows joins and leaves at once, mid-night too, also when player 2 joins with no free marine to take; the night's income uses the table in play at dawn, and the day banner reads "NORMAL · CO-OP".
- **Sharing:** either player can do the tasks, pause (also while the other has the order menu open, which closes) and use every menu, and switching skips the other player's marine. Each player has their own aim helper mode (Settings shows player 1's; a short tap of Back or T cycles it, so holding Back to leave doesn't). The first-night hints and new-alien warnings, the Grabber arrow in each half and the radio follow both players; tour steps name both players' keys ("[P1 Q] [P2 LB]").
- **Camera:** each half's camera leans 3 cells toward the aim, 4 (as single player) when the half is a full 16:9 view (32:9).

### Radio and voices

`Radio` plays one line at a time with cooldowns and a subtitle: marines on the radio at night (night start, waves, help calls, breaches, buildings under attack, Bruisers, orders, low ammo, dawn and more), Colony control on the day shift, and the story's two characters. Six voices plus Ilić and Shale (ElevenLabs); night lines are radio-filtered; alarm lines are panicked or urgent. Settings: voice volume and subtitles. See [Audio](#audio).

### Scoring and high scores

Local lists only (PlayerPrefs): one per mode (campaign, endless shift), difficulty and player count, ten entries each. Points (`CampaignSettings.scoring`): 250 per night survived, 100 per colonist alive, 2 per alien killed; on a won campaign 300 per marine home and 3000 for the evacuation; +1500 for exposing the cold store; −500 per lost night retried and −250 per generator lost, never below 0. A lost night offers "Retry from day N" or "End the run"; a run that makes its list gets three arcade initials.

## Controls

| Action | Keyboard and mouse | Gamepad (Xbox layout) |
|---|---|---|
| Move | WASD | Left stick |
| Aim | Mouse | Right stick (no aim assist) |
| Fire | Left click | RT |
| Special / tier 2 | Right click | LT (hold to aim a grenade) |
| Reload | R | X |
| Swap weapon | Q | Y |
| Dive roll | Space | A |
| Shove | F | R3 |
| Switch marine | Shift (to the marine calling), 1–3 | LB / RB |
| Squad orders | C | D-pad up |
| Throw a flare | G | B |
| Aim helper (cycle) | T | View |
| Pause | Esc | Start |

**Mouse cursor:** it hides as soon as a gamepad is used (a stick, the D-pad, any button) on every screen, and comes back when the mouse moves, clicks or scrolls; at night it also stays hidden while the crosshair stands in for it.

**Aim helper:** a crosshair and a red laser sight that stops where a shot would hit, cycled Off → Crosshair → Laser → Both and remembered between sessions (the crosshair snaps to the night picture's art pixels); crosshair only by default. It's a player setting (Settings and T / View), not part of the difficulty.

Keyboard and mouse and gamepad are both fully supported. All menus and the build-spot map are navigable with the D-pad, A and B. All input goes through the Input System with one action map.

## Art

- **Perspective:** true top-down. Characters rotate freely, walls are flat.
- **Scale:** 16×16 tiles. The game shows **960×540** art pixels (60 × 34 cells) at 16 PPU, and **1080p is the standard** (exactly ×2, ×4 at 4K). Units have 32×32 canvases (Bruiser 48×48), sized against the map, and buildings are drawn at their real size (1×). Everything follows [ART_STYLE.md](ART_STYLE.md) and one shared palette.
- **Pixel Perfect Camera:** reference resolution 960×540, Assets Pixels Per Unit 16. Every sprite uses the same Pixels Per Unit, Point filtering, no compression and no mip maps, and is never scaled in the scene.
- **Wide screens:** 16:9 is the minimum shape, and 21:9 and 32:9 are supported: the view stays 34 cells tall and shows more of the map to the sides (up to 120 cells at 32:9), with open ground drawn around the map. In co-op on a 32:9 screen each player gets a full 16:9 half.
- **Readability at this scale:** marines are only about 54px across on a 1080p screen, so:
  - every sprite has a dark 1px outline and a strong silhouette;
  - the controlled marine needs no marker: the YOU on the squad card shows who you are, and in co-op each player has a coloured disc and crosshair;
  - aliens have glowing eyes and a faint light so they read in the dark;
  - the HUD and menus are on their own UI canvas at a higher resolution, not at the game's pixel grid, so text stays readable.

## Third-party assets

| Asset | Use |
|---|---|
| **SemaPyrus TopDown Weather System** (Asset Store, in `Assets/SemaPyrus/`) | Rain, fog and wind for atmosphere and play: fog limits sight, rain hides sound. Its own rain, wind and thunder sounds are the one exception to ElevenLabs-only audio. Its day/night manager and game clock aren't used: the shift clock is our own. |
| **PALands Set 1, 16×16** | Colony ground (dirt, grass, gravel), concrete and stone floors, ruined buildings, fences, props, animated bonfire and burning trash cans. |
| **PALands Set 2, 16×16** | Alien rock pillars, cliffs and cave walls outside the fence, water. |

Paid assets aren't in this repository; see the [README](../README.md#what-isnt-in-this-repository).

## Audio

Everything comes from ElevenLabs: sound effects, marine radio lines, a command or announcer voice, the story's voices and music, except the weather asset's rain, wind and thunder. Each generated file is credited in `CREDITS.md`.

- **Music:** a calm, tense track for the day, and at night three tracks that follow how many aliens are alive: tense, combat and intense.
- **Volume by the screen:** a sound plays at full volume anywhere on screen and fades out over 24 cells beyond the screen's edge, panned by where it is across the screen. Off-screen alarms and radio calls play from the direction of the trouble.
- **Co-op:** a sound is at full volume within a single-player view around either player and fades over the same 24 cells beyond it, so nothing is quieter than in single player; it is panned from the point between the players, at most 0.4 (both share the speakers). Sirens, horns and stings are not placed at all: centred, full volume (`GameAudio.Place`, `PlayEverywhere`). The swarm follows the crowd around the busier player.
- **Radio ducking:** while a radio line plays, effects and ambience go down to 0.56 (5 dB) and the music to 0.7 (3 dB), in 0.15 s, and come back up over 0.6 s after the line (`GameAudio.Duck`); menu sounds and the weather asset's rain and wind aren't ducked.
- **Aliens:** each alien type has a movement sound (footsteps, skittering) played now and then while it moves, and a low swarm ambience follows how many aliens are near the camera; alien attacks and deaths are louder and fade less with distance.
- **Licence:** paid ElevenLabs plans include commercial use. Music is allowed for an **Indie Game**: under $500,000 in revenue, from a developer under $1,000,000 a year from all games ([Music Terms](https://elevenlabs.io/music-terms)).

## Originality

Inspired by the *Alien* films, but everything is original. Genre tropes (an evil corporation, a colony overrun by parasitic creatures, marines) are free to use. Specific names, designs and text are not.

- **Names:** no Weyland-Yutani, Nostromo, Sulaco, LV-426, Hadley's Hope, Xenomorph, facehugger, chestburster, Ripley, Hicks, Vasquez, colonial marines branding, or close variations. The game, the colony Tessaly-9, the studio Mirror Noir Games, the characters and the aliens have original names; the weapons and upgrades use plain words.
- **Designs:** no Giger silhouette (elongated head, inner jaw), no M41A pulse rifle or smart gun look, no motion tracker look or sound.
- **Quotes:** no famous quotes or lines close enough to be recognized.
