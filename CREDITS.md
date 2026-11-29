# Credits

## Art

- Ground tiles, floor tiles, vent grates and some props, including the animated bonfire: **PostApo Lands SET1** (https://szadiart.itch.io/postapo-lands-set1) and **PostApo Lands SET2** (https://szadiart.itch.io/postapo-lands-set2) by **Szadi art.** (16×16), bought sprite packs used under the author's licence. Not included in the source repository. (Called PALands in the code and docs.)
- Characters, effects and UI art marked as picked in `Tools/Art/clean_sprites.py`: generated with **PixelLab** (pixellab.ai), which gives the creator ownership of the output. Since 2026-11-07 that includes the top-down street lamps, burning barrel (animated with PixelLab), crate stacks, generator, turret base and blood splats, the Drooler and Hopper with their animations, the marines' dive roll, and their face-down fallen poses and death animations (2026-11-08), the supply drop's landing pad and crate and the breaker box (2026-11-09), and the fence rail in `Assets/Art/Map/fence_*.png` (cut from a PixelLab Pro image by `Tools/Art/draw_map_tiles.py`), and the marines without their rifle (PixelLab Pro inpainting) and the four guns in hand, `gun_*.png` (2026-11-20).
- The ending's three pictures (`Assets/Resources/Ending/ending_*.png`, 2026-11-08): generated with **PixelLab Pro**, with the title art as the style reference.
- The story's eleven pictures (`Assets/Resources/Story/story_*.png`, from 2026-11-11): generated with **PixelLab Pro**, with the ending's landing picture as the style reference.
- The title picture (`Assets/Art/UI/title.png`): generated with **PixelLab**, then graded for night and given rain and fog by script (`Tools/Art/weather_title.py`).
- Fence, gate, crate and small effect sprites: drawn for this project by script (`Tools/Art/`). The shove ring and the veterancy chevrons are drawn in code.
- Everything else is placeholder art made for this project.

## Code and effects

- Alien pathfinding: **A* Pathfinding Project** (free version 4.2.17) by Aron Granberg, arongranberg.com. Not included in the source repository.
- Weather effects (rain, fog, thunderstorm), including the rain, wind and thunder sounds (converted to Ogg Vorbis for the game): **TopDown Weather System** by SemaPyrus, from the Unity Asset Store. Not included in the source repository.

## Studio mark

- The Mirror Noir Games mark (`Assets/Resources/Branding/StudioMark.png`, shapes in `Tools/Art/Branding/StudioMark.svg`) comes from the Extraterrestrials project, drawn by its `tools/branding/make-branding.sh`.

## Font

- **Press Start 2P** by CodeMan38 (The Press Start 2P Project Authors), from Google Fonts. SIL Open Font License 1.1; the licence is in `Assets/Resources/Fonts/PressStart2P-OFL.txt`.
- **Jost** (Light) by The Jost Project Authors (indestructible type*), for the studio card. SIL Open Font License 1.1; the licence is in `Assets/Resources/Fonts/Jost-OFL.txt`.

## Audio

All sound effects and music were generated with [ElevenLabs](https://elevenlabs.io) (Creator plan, commercial use; music under the ElevenLabs Music Terms for indie games), on 2026-11-05 (rifle, shotgun, machine gun, grenade launch, generator hum and klaxon regenerated the same day; the rifle and shotgun clips trimmed and one rifle clip raised in level with ffmpeg). The prompts are in `Tools/Audio/sfx.json` and `Tools/Audio/music.json`.

### Music (ElevenLabs Music)

| File | Use |
|---|---|
| `Assets/Audio/Music/day.mp3` | Title and day shift |
| `Assets/Audio/Music/night_tense.mp3` | Night, small swarm (regenerated 2026-11-07 without the ticking) |
| `Assets/Audio/Music/night_combat.mp3` | Night, a handful of aliens attacking (2026-11-09, second version: driving drums and bass) |
| `Assets/Audio/Music/night_intense.mp3` | Night, big swarm |
| `Assets/Audio/Music/title.mp3` | Title screen (2026-11-08) |
| `Assets/Audio/Music/game_over.mp3` | After a lost night (2026-11-08) |
| `Assets/Audio/Music/evacuation.mp3` | The campaign won (2026-11-08) |

### Sound effects (ElevenLabs Sound Effects)

| Files | Sound |
|---|---|
| `rifle_shot_1.mp3` | rifle shot |
| `shotgun_shot_1.mp3`, `shotgun_shot_2.mp3` | shotgun shot (regenerated 2026-11-07) |
| `machinegun_shot_1.mp3` | machinegun shot |
| `flamethrower_loop_1.mp3` | flamethrower loop |
| `reload_1.mp3` | reload |
| `grenade_launch_1.mp3` | grenade launch |
| `explosion_1.mp3` | explosion |
| `runner_attack_1.mp3`, `runner_attack_2.mp3` | Sprinter attack (regenerated 2026-11-07) |
| `runner_death_1.mp3`, `runner_death_2.mp3` | Sprinter death |
| `crawler_attack_1.mp3`, `crawler_attack_2.mp3` | crawler attack (raised in level with ffmpeg 2026-11-07) |
| `crawler_death_1.mp3`, `crawler_death_2.mp3` | crawler death (raised in level with ffmpeg 2026-11-07) |
| `brute_attack_1.mp3`, `brute_attack_2.mp3` | Bruiser attack (regenerated 2026-11-07) |
| `brute_death_1.mp3`, `brute_death_2.mp3` | Bruiser death |
| `alien_call_1.mp3`, `alien_call_2.mp3` | alien call |
| `generator_hum_1.mp3` | generator hum |
| `alarm_help_1.mp3`, `alarm_help_2.mp3` | alarm help |
| `alarm_structure_1.mp3` | alarm structure |
| `fire_loop_1.mp3` | fire crackle (loop) |
| `snatcher_grab_1.mp3`, `snatcher_grab_2.mp3` | Grabber grab screech (2026-11-06) |
| `snatcher_death_1.mp3`, `snatcher_death_2.mp3` | Grabber death (2026-11-06) |
| `alarm_abduction_1.mp3` | abduction alarm (2026-11-06) |
| `runner_move_1.mp3`, `runner_move_2.mp3` | Sprinter moving (2026-11-07) |
| `crawler_move_1.mp3` | Crawler moving (2026-11-07) |
| `brute_move_1.mp3` | Bruiser moving (2026-11-07) |
| `snatcher_move_1.mp3`, `snatcher_move_2.mp3` | Grabber moving (2026-11-07) |
| `swarm_loop_1.mp3`, `swarm_loop_2.mp3` | swarm ambience (loop, 2026-11-07) |
| `victory_sting_1.mp3` | victory sting when a night is survived (2026-11-07) |
| `fence_crash_1.mp3`, `fence_crash_2.mp3` | fence torn down by a Bruiser (2026-11-07) |
| `marine_roll_1.mp3` | marine dive roll (2026-11-08) |
| `spitter_windup_1.mp3` | Drooler swelling up before it spits (2026-11-08) |
| `spitter_spit_1.mp3` | Drooler spit (2026-11-08) |
| `acid_splash_1.mp3` | acid splash (2026-11-08) |
| `spitter_death_1.mp3` | Drooler death (2026-11-08) |
| `spitter_move_1.mp3` | Drooler moving (2026-11-08) |
| `leaper_windup_1.mp3` | Hopper crouching before a jump (2026-11-08) |
| `leaper_leap_1.mp3` | Hopper jump (2026-11-08) |
| `leaper_attack_1.mp3` | Hopper landing bite (2026-11-08) |
| `leaper_death_1.mp3` | Hopper death (2026-11-08) |
| `leaper_move_1.mp3` | Hopper moving (2026-11-08) |
| `ui_move_1.mp3` | menu cursor click (the first take of the confirm prompt) (2026-11-08) |
| `ui_confirm_1.mp3` | menu confirm click (the second take of the cursor prompt) (2026-11-08) |
| `ui_back_1.mp3` | menu back click (2026-11-08) |
| `ui_page_1.mp3` | day-shift page click (2026-11-08) |
| `ui_buy_1.mp3` | cash register on purchases (2026-11-08) |
| `ui_denied_1.mp3` | can't-afford buzz (2026-11-08) |
| `hit_alien_1.mp3` | bullet hitting an alien (2026-11-08) |
| `hit_wall_1.mp3`, `hit_wall_2.mp3` | bullet hitting a wall (2026-11-08) |
| `dry_fire_1.mp3` | empty trigger click (2026-11-08) |
| `weapon_swap_1.mp3` | weapon swap (2026-11-08) |
| `grenade_bounce_1.mp3` | grenade landing (2026-11-08) |
| `low_ammo_1.mp3` | low ammo beep (2026-11-08) |
| `marine_hurt_1.mp3`, `marine_hurt_2.mp3` | marine hurt grunt (2026-11-08) |
| `marine_death_1.mp3`, `marine_death_2.mp3` | marine death (2026-11-08) |
| `heartbeat_loop_1.mp3`, `heartbeat_loop_2.mp3` | low-health heartbeat (loop) (2026-11-08) |
| `alien_hurt_1.mp3`, `alien_hurt_2.mp3` | alien hurt shriek (2026-11-08) |
| `crawler_dig_1.mp3`, `crawler_dig_2.mp3` | Crawler digging (loop) (2026-11-08) |
| `burrow_emerge_1.mp3` | alien out of a burrow (2026-11-08) |
| `burrow_collapse_1.mp3` | burrow collapsing (2026-11-08) |
| `shelter_hit_1.mp3`, `shelter_hit_2.mp3` | blow on the shelter (2026-11-08) |
| `generator_damage_1.mp3` | generator sparks (2026-11-08) |
| `generator_down_1.mp3` | generator failing (2026-11-08) |
| `generator_explode_1.mp3` | the generator blowing up (2026-11-11; the second of two takes, the other dropped) |
| `light_flicker_1.mp3` | floodlight buzz (2026-11-08) |
| `turret_build_1.mp3` | turret built (2026-11-08) |
| `turret_destroyed_1.mp3` | turret destroyed (2026-11-08) |
| `night_start_1.mp3` | nightfall sting (2026-11-08) |
| `wave_siren_1.mp3` | wave siren (2026-11-08) |
| `horde_horn_1.mp3` | horde horn (2026-11-08) |
| `defeat_sting_1.mp3` | defeat sting (2026-11-08) |
| `night_ambience_1.mp3`, `night_ambience_2.mp3` | night ambience (loop, raised in level with ffmpeg) (2026-11-08) |
| `day_ambience_1.mp3`, `day_ambience_2.mp3` | day ambience (loop, raised in level with ffmpeg) (2026-11-08) |
| `shove_1.mp3`, `shove_2.mp3` | rifle-butt shove (2026-11-08) |
| `mg_brace_1.mp3`, `mg_brace_2.mp3` | machine gun bracing (2026-11-08) |
| `fire_line_1.mp3`, `fire_line_2.mp3` | flamethrower fire line (2026-11-08) |
| `ship_landing_1.mp3`, `ship_landing_2.mp3` | evacuation ship landing, in the ending (2026-11-08) |
| `supply_land_1.mp3` | supply crate landing on its pad (side task, 2026-11-09) |
| `supply_pickup_1.mp3` | picking up the supply crate (2026-11-09) |
| `supply_drop_1.mp3` | dropping the supply crate (2026-11-09) |
| `supply_delivered_1.mp3` | supply crate handed in at the shelter (2026-11-09) |
| `colonists_found_1.mp3` | stranded colonists coming out of hiding (side task, 2026-11-09) |
| `breaker_trip_1.mp3` | breaker tripping, lamps powering down (side task, 2026-11-09) |
| `breaker_reset_1.mp3` | breaker reset, lamps powering up (2026-11-09) |
| `flare_ignite_1.mp3` | a flare struck and thrown (2026-11-11) |
| `flare_burn_1.mp3` | a burning flare's hiss, looped (2026-11-11) |
| `power_down_1.mp3` | the colony's power cutting out (2026-11-11) |
| `power_up_1.mp3` | the power coming back on (2026-11-11) |
| `sparks_1.mp3`, `sparks_2.mp3` | sparks from the hurt generator and junction boxes (2026-11-13) |
| `fan_hum_1.mp3`, `fan_hum_2.mp3` | roof fan hum (loop) (2026-11-13) |
| `vent_hiss_1.mp3`, `vent_hiss_2.mp3` | steam hissing from a vent grate (2026-11-13) |
| `windsock_flutter_1.mp3`, `windsock_flutter_2.mp3` | windsock flapping in rain and storms (loop) (2026-11-13) |

Sound effect files are in `Assets/Audio/SFX/`.

### Voices

All voices were designed and spoken with [ElevenLabs](https://elevenlabs.io) (Creator plan, commercial use) on 2026-11-07: six voices designed from text descriptions (Voice Design, `eleven_ttv_v3`) and picked by ear, then the 98 approved lines spoken with text to speech (`eleven_v3`), plus three dawn mop-up lines and four fence-breach lines the same day. The lines and who says them are in `Tools/Audio/voices.json`; the alarm lines were spoken again the same day with audio tags for urgency.

| Voice | Speaks |
|---|---|
| GS Okafor | Sgt. Okafor: the night radio lines, posts and loadouts |
| GS Lindqvist | Cpl. Lindqvist: the same |
| GS Moreno | Pvt. Moreno: the same |
| GS Recruit A | Achebe, Silva, Doyle: the same, and their hiring lines |
| GS Recruit B | Nakamura, Brandt, Kowal: the same, and their hiring lines |
| GS Colony Control | Colony control: the day shift |
| GS Rosa Ilic (chief engineer) | Rosa Ilić, chief engineer: the story beats and quest radio (added 2026-11-11) |
| GS Garrett Shale (company liaison) | Garrett Shale, company liaison: the story beats (added 2026-11-11) |

On 2026-11-18 Nakamura moved to Recruit B and Doyle to Recruit A, so each voice matches the marine's portrait; their hiring lines were spoken again in the new voice with the same model (`recruit_b/d_hire_1`, `recruit_a/d_hire_6`).

On 2026-11-08 Colony control spoke two more lines for the ending with the same voice and model: the evacuation (`e_evacuation_1`) and the company's offer to stay on (`e_stay_1`).

On 2026-11-11 the three marines and both recruit voices spoke two lines for going to defend a turret (`o_respond_turret_1`, `o_respond_turret_2`), with the same voices and model.

Also on 2026-11-11 the same five voices spoke seven radio calls for cunning alien waves, with the same model and the urgent style: a group flanking round to the north, east, south or west (`n_flank_north_1`, `n_flank_east_1`, `n_flank_south_1`, `n_flank_west_1`) and a wave keeping away from the turrets (`n_probe_1` to `n_probe_3`).

Also on 2026-11-11, for the generator blowing up: the five marine voices spoke two radio calls (`n_generator_lost_1` panicked, `n_generator_lost_2` urgent), and Colony control two day lines (`d_generator_down_1`, `d_generator_rebuilt_1`), with the same voices and model.

Also on 2026-11-11, for the campaign story (The Cold Store): two more voices designed from text descriptions (Voice Design, `eleven_ttv_v3`, three candidates each, picked by ear on the Cold Store Voices page), Rosa Ilić and Garrett Shale, spoke the 34 approved story lines with the same model: 26 by Ilić (the morning beats `i_*`, the quest radio `n_q1_*` to `n_q5_*`, with `n_q3_start_1` and `n_q5_hit_1` in the urgent style) and 8 by Shale (`s_*` and the company-channel call `n_q3_shale_1`).

On 2026-11-12 Ilić spoke one more line with the same voice and model, for the quest lost after the cold store was found (`i_lost_late_1`, her 27th), and both quest-lost lines (`i_lost_1`, `i_lost_late_1`) were spoken again with the audio tags [disappointed] [bitter] at the most expressive setting (the `bitter` style), picked from two styles on the Quest Lost Take page.

Also on 2026-11-12 the five marine voices spoke two replies for going to defend the transmitter mast (`o_respond_mast_1`, `o_respond_mast_2`), with the same model, through the radio filter.

Voice files are in `Assets/Audio/Voice/<voice>/`. The night lines have a radio sound added with ffmpeg (`Tools/Audio/radio_filter.py`); the untouched originals are in `Art/ElevenLabs/Voice/`.
