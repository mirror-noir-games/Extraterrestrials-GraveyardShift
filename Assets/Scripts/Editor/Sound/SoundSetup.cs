using System.IO;
using System.Linq;
using GraveyardShift.Aliens;
using GraveyardShift.Combat;
using GraveyardShift.Sound;
using UnityEditor;
using UnityEngine;

namespace GraveyardShift.Editor
{
    /// <summary>
    /// Turns the generated clips in Assets/Audio/SFX (named id_1.mp3, id_2.mp3...) into SoundEffect assets in
    /// Assets/Data/Sounds, and hooks them up to the sound library, the weapons and the aliens; also puts the music
    /// from Assets/Audio/Music in the library. Safe to re-run:
    /// it refreshes each effect's clip list but keeps tuned volumes and limits, and only fills empty references.
    /// </summary>
    public static class SoundSetup
    {
        const string ClipFolder = "Assets/Audio/SFX";
        const string EffectFolder = "Assets/Data/Sounds";
        const string MusicFolder = "Assets/Audio/Music";
        const string LibraryPath = "Assets/Resources/SoundLibrary.asset";

        /// <summary>Ambient loops on the map are heard within a range of the marine (cells), louder the closer; 0 = by the view.</summary>
        internal static float Range(string id) => id switch
        {
            // Ambient loops on the map and each alien's footsteps and skittering: all heard within 15 cells of you.
            "fire_loop" or "generator_hum" or "fan_hum" or "vent_hiss" or "windsock_flutter" or "sparks" => 15f,
            "runner_move" or "crawler_move" or "brute_move" or "snatcher_move" or "spitter_move" or "leaper_move" => 15f,
            _ => 0f,
        };

        // Starting values for a new effect: volume, max voices, min interval, falloff, pitch variance.
        static (float volume, int voices, float interval, float falloff, float pitch) Defaults(string id) => id switch
        {
            "rifle_shot" => (0.5f, 6, 0.03f, 1f, 0.05f),
            "shotgun_shot" => (0.65f, 4, 0.05f, 1f, 0.05f),
            "machinegun_shot" => (0.45f, 8, 0.03f, 1f, 0.06f),
            "flamethrower_loop" => (0.55f, 1, 0f, 1f, 0f),
            "reload" => (0.55f, 3, 0.1f, 1f, 0.04f),
            "grenade_launch" => (0.65f, 3, 0.05f, 1f, 0.05f),
            "explosion" => (0.85f, 4, 0.05f, 0.8f, 0.08f),
            "turret_shot" => (0.35f, 6, 0.05f, 1f, 0.06f),
            "supply_land" => (0.75f, 1, 1f, 0.5f, 0f),
            "supply_pickup" or "supply_drop" => (0.6f, 2, 0.2f, 0.8f, 0.04f),
            "supply_delivered" => (0.6f, 1, 0.5f, 0f, 0f),
            "colonists_found" => (0.6f, 1, 1f, 0.6f, 0f),
            "breaker_trip" or "breaker_reset" => (0.7f, 1, 1f, 0.4f, 0f),
            "flare_ignite" => (0.6f, 3, 0.1f, 0.8f, 0.06f),
            "flare_burn" => (0.25f, 5, 0f, 1f, 0f),
            "power_down" or "power_up" => (0.8f, 1, 1f, 0f, 0f),
            "runner_attack" or "crawler_attack" => (0.65f, 4, 0.08f, 0.6f, 0.12f),
            "runner_death" or "crawler_death" => (0.65f, 5, 0.05f, 0.6f, 0.12f),
            "brute_attack" => (0.7f, 3, 0.1f, 0.6f, 0.08f),
            "brute_death" => (0.55f, 3, 0.1f, 0.6f, 0.08f),
            "runner_move" or "crawler_move" or "brute_move" or "snatcher_move" => (0.825f, 4, 0.12f, 1f, 0.12f),
            "swarm_loop" => (0.12f, 1, 0f, 0f, 0f),
            "alien_call" => (0.3f, 1, 2f, 0f, 0.12f),
            "generator_hum" => (0.4f, 1, 0f, 1f, 0f),
            "fire_loop" => (0.4f, 1, 0f, 1f, 0f),
            "alarm_help" => (0.6f, 2, 0.5f, 0.25f, 0f),
            "alarm_structure" => (0.5f, 1, 1f, 0f, 0f),
            "alarm_abduction" => (0.6f, 2, 1f, 0.25f, 0f),
            "victory_sting" => (0.8f, 1, 1f, 0f, 0f),
            "fence_crash" => (0.85f, 2, 0.3f, 0.5f, 0.08f),
            "marine_roll" => (0.6f, 2, 0.1f, 1f, 0.08f),
            "shove" => (0.7f, 2, 0.1f, 0.8f, 0.08f),
            "mg_brace" => (0.6f, 2, 0.2f, 0.8f, 0.05f),
            "fire_line" => (0.75f, 2, 0.3f, 0.6f, 0.05f),
            "ship_landing" => (0.8f, 1, 1f, 0f, 0f),
            "spitter_windup" or "leaper_windup" => (0.7f, 3, 0.1f, 0.6f, 0.08f),
            "spitter_spit" or "leaper_leap" => (0.65f, 4, 0.05f, 0.6f, 0.1f),
            "acid_splash" => (0.55f, 4, 0.05f, 0.6f, 0.1f),
            "leaper_attack" => (0.7f, 3, 0.08f, 0.6f, 0.1f),
            "spitter_death" or "leaper_death" => (0.6f, 4, 0.05f, 0.6f, 0.12f),
            "spitter_move" or "leaper_move" => (0.825f, 4, 0.12f, 1f, 0.12f),
            "snatcher_grab" => (0.5f, 2, 0.2f, 0.6f, 0.08f),
            "snatcher_death" => (0.5f, 2, 0.1f, 0.6f, 0.08f),
            "ui_move" or "ui_page" => (0.35f, 2, 0.04f, 0f, 0.03f),
            "ui_confirm" or "ui_back" => (0.45f, 2, 0.04f, 0f, 0.03f),
            "ui_buy" => (0.55f, 2, 0.1f, 0f, 0.02f),
            "ui_denied" => (0.45f, 1, 0.2f, 0f, 0f),
            "hit_alien" => (0.4f, 6, 0.04f, 1f, 0.12f),
            "hit_wall" => (0.3f, 4, 0.05f, 1f, 0.12f),
            "dry_fire" => (0.6f, 1, 0.25f, 1f, 0.03f),
            "weapon_swap" => (0.55f, 2, 0.1f, 1f, 0.05f),
            "grenade_bounce" => (0.55f, 3, 0.05f, 1f, 0.08f),
            "low_ammo" => (0.6f, 1, 2f, 0f, 0f),
            "marine_hurt" => (0.6f, 3, 0.15f, 0.6f, 0.08f),
            "marine_death" => (0.8f, 2, 0.2f, 0.4f, 0.05f),
            "heartbeat_loop" => (0.45f, 1, 0f, 0f, 0f),
            "alien_hurt" => (0.35f, 4, 0.06f, 0.8f, 0.15f),
            "crawler_dig" => (0.5f, 2, 0f, 0.8f, 0f),
            "burrow_emerge" => (0.55f, 3, 0.15f, 0.7f, 0.1f),
            "burrow_collapse" => (0.7f, 2, 0.2f, 0.5f, 0.06f),
            "shelter_hit" => (0.5f, 2, 0.35f, 0.5f, 0.08f),
            "generator_damage" => (0.5f, 2, 0.6f, 0.5f, 0.08f),
            "generator_down" => (0.85f, 1, 1f, 0f, 0f),
            "generator_explode" => (1f, 1, 1f, 0f, 0f),
            "light_flicker" => (0.4f, 2, 0.5f, 0.8f, 0.06f),
            // Colony ambience (World/Ambient): quiet, heard only close by.
            "sparks" => (0.4f, 3, 0.15f, 1f, 0.1f),
            "fan_hum" => (0.4f, 6, 0f, 1f, 0f),
            "vent_hiss" => (0.4f, 2, 0.4f, 1f, 0.1f),
            "windsock_flutter" => (0.4f, 2, 0f, 1f, 0f),
            "turret_build" => (0.6f, 2, 0.2f, 0f, 0.03f),
            "turret_destroyed" => (0.8f, 2, 0.2f, 0.5f, 0.06f),
            "night_start" => (0.7f, 1, 2f, 0f, 0f),
            "wave_siren" => (0.4f, 1, 5f, 0f, 0f),
            "horde_horn" => (0.7f, 1, 5f, 0f, 0f),
            "defeat_sting" => (0.8f, 1, 2f, 0f, 0f),
            "night_ambience" => (0.35f, 1, 0f, 0f, 0f),
            "day_ambience" => (0.3f, 1, 0f, 0f, 0f),
            _ => (0.7f, 4, 0.03f, 1f, 0.06f),
        };

        [MenuItem("Tools/Graveyard Shift/Audio/Set Up Audio")]
        public static void Run()
        {
            Directory.CreateDirectory(EffectFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(LibraryPath));

            var groups = AssetDatabase.FindAssets("t:AudioClip", new[] { ClipFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(p => p)
                .GroupBy(p => Path.GetFileNameWithoutExtension(p).Substring(0, Path.GetFileNameWithoutExtension(p).LastIndexOf('_')));

            var library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<SoundLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            foreach (var group in groups)
            {
                var effect = EffectFor(group.Key);
                effect.clips = group.Select(AssetDatabase.LoadAssetAtPath<AudioClip>).ToArray();
                EditorUtility.SetDirty(effect);
                Hook(group.Key, effect, library);
            }

            // Turrets fire the rifle's shot (decided 2026-11-09), at the rifle's volume and pitch spread, but keep their
            // own effect so they have their own voice limit and don't take the marines' rifle voices.
            var rifle = AssetDatabase.LoadAssetAtPath<SoundEffect>($"{EffectFolder}/{AssetName("rifle_shot")}.asset");
            if (rifle != null)
            {
                var turret = EffectFor("turret_shot");
                turret.clips = rifle.clips;
                turret.volume = rifle.volume;
                turret.pitchVariance = rifle.pitchVariance;
                EditorUtility.SetDirty(turret);
                Hook("turret_shot", turret, library);
            }

            library.dayMusic = Fill(library.dayMusic, Music("day"));
            library.nightTense = Fill(library.nightTense, Music("night_tense"));
            library.nightCombat = Fill(library.nightCombat, Music("night_combat"));
            library.nightIntense = Fill(library.nightIntense, Music("night_intense"));
            library.titleMusic = Fill(library.titleMusic, Music("title"));
            library.gameOverMusic = Fill(library.gameOverMusic, Music("game_over"));
            library.evacuationMusic = Fill(library.evacuationMusic, Music("evacuation"));

            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log("Audio set up.");
        }

        /// <summary>rifle_shot → RifleShot.</summary>
        static string AssetName(string id) => string.Concat(id.Split('_').Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1)));

        static SoundEffect EffectFor(string id)
        {
            string path = $"{EffectFolder}/{AssetName(id)}.asset";
            var effect = AssetDatabase.LoadAssetAtPath<SoundEffect>(path);
            if (effect != null)
            {
                return effect;
            }
            effect = ScriptableObject.CreateInstance<SoundEffect>();
            var d = Defaults(id);
            effect.volume = d.volume;
            effect.maxVoices = d.voices;
            effect.minInterval = d.interval;
            effect.falloff = d.falloff;
            effect.pitchVariance = d.pitch;
            effect.range = Range(id);
            AssetDatabase.CreateAsset(effect, path);
            return effect;
        }

        static void Hook(string id, SoundEffect effect, SoundLibrary library)
        {
            switch (id)
            {
                case "reload": library.reload = Fill(library.reload, effect); break;
                case "ui_move": library.uiMove = Fill(library.uiMove, effect); break;
                case "ui_confirm": library.uiConfirm = Fill(library.uiConfirm, effect); break;
                case "ui_back": library.uiBack = Fill(library.uiBack, effect); break;
                case "ui_page": library.uiPage = Fill(library.uiPage, effect); break;
                case "ui_buy": library.uiBuy = Fill(library.uiBuy, effect); break;
                case "ui_denied": library.uiDenied = Fill(library.uiDenied, effect); break;
                case "hit_alien": library.hitAlien = Fill(library.hitAlien, effect); break;
                case "hit_wall": library.hitWall = Fill(library.hitWall, effect); break;
                case "dry_fire": library.dryFire = Fill(library.dryFire, effect); break;
                case "weapon_swap": library.weaponSwap = Fill(library.weaponSwap, effect); break;
                case "grenade_bounce": library.grenadeBounce = Fill(library.grenadeBounce, effect); break;
                case "low_ammo": library.lowAmmo = Fill(library.lowAmmo, effect); break;
                case "marine_hurt": library.marineHurt = Fill(library.marineHurt, effect); break;
                case "marine_death": library.marineDeath = Fill(library.marineDeath, effect); break;
                case "heartbeat_loop": library.heartbeat = Fill(library.heartbeat, effect); break;
                case "alien_hurt": library.alienHurt = Fill(library.alienHurt, effect); break;
                case "crawler_dig": library.crawlerDig = Fill(library.crawlerDig, effect); break;
                case "burrow_emerge": library.burrowEmerge = Fill(library.burrowEmerge, effect); break;
                case "burrow_collapse": library.burrowCollapse = Fill(library.burrowCollapse, effect); break;
                case "shelter_hit": library.shelterHit = Fill(library.shelterHit, effect); break;
                case "generator_damage": library.generatorDamage = Fill(library.generatorDamage, effect); break;
                case "generator_down": library.generatorDown = Fill(library.generatorDown, effect); break;
                case "generator_explode": library.generatorExplode = Fill(library.generatorExplode, effect); break;
                case "light_flicker": library.lightFlicker = Fill(library.lightFlicker, effect); break;
                case "turret_build": library.turretBuild = Fill(library.turretBuild, effect); break;
                case "turret_destroyed": library.turretDestroyed = Fill(library.turretDestroyed, effect); break;
                case "night_start": library.nightStart = Fill(library.nightStart, effect); break;
                case "wave_siren": library.waveSiren = Fill(library.waveSiren, effect); break;
                case "horde_horn": library.hordeHorn = Fill(library.hordeHorn, effect); break;
                case "defeat_sting": library.defeatSting = Fill(library.defeatSting, effect); break;
                case "night_ambience": library.nightAmbience = Fill(library.nightAmbience, effect); break;
                case "day_ambience": library.dayAmbience = Fill(library.dayAmbience, effect); break;
                case "grenade_launch": library.grenadeLaunch = Fill(library.grenadeLaunch, effect); break;
                case "explosion": library.explosion = Fill(library.explosion, effect); break;
                case "turret_shot": library.turretShot = Fill(library.turretShot, effect); break;
                case "supply_land": library.supplyLand = Fill(library.supplyLand, effect); break;
                case "supply_pickup": library.supplyPickup = Fill(library.supplyPickup, effect); break;
                case "supply_drop": library.supplyDrop = Fill(library.supplyDrop, effect); break;
                case "supply_delivered": library.supplyDelivered = Fill(library.supplyDelivered, effect); break;
                case "colonists_found": library.colonistsFound = Fill(library.colonistsFound, effect); break;
                case "breaker_trip": library.breakerTrip = Fill(library.breakerTrip, effect); break;
                case "breaker_reset": library.breakerReset = Fill(library.breakerReset, effect); break;
                case "flare_ignite": library.flareIgnite = Fill(library.flareIgnite, effect); break;
                case "flare_burn": library.flareBurn = Fill(library.flareBurn, effect); break;
                case "power_down": library.powerDown = Fill(library.powerDown, effect); break;
                case "power_up": library.powerUp = Fill(library.powerUp, effect); break;
                case "sparks": library.sparks = Fill(library.sparks, effect); break;
                case "fan_hum": library.fanHum = Fill(library.fanHum, effect); break;
                case "vent_hiss": library.ventHiss = Fill(library.ventHiss, effect); break;
                case "windsock_flutter": library.windsockFlutter = Fill(library.windsockFlutter, effect); break;
                case "alien_call": library.alienCall = Fill(library.alienCall, effect); break;
                case "generator_hum": library.generatorHum = Fill(library.generatorHum, effect); break;
                case "fire_loop": library.fire = Fill(library.fire, effect); break;
                case "alarm_help": library.alarmHelp = Fill(library.alarmHelp, effect); break;
                case "alarm_structure": library.alarmStructure = Fill(library.alarmStructure, effect); break;
                case "alarm_abduction": library.alarmAbduction = Fill(library.alarmAbduction, effect); break;
                case "victory_sting": library.victorySting = Fill(library.victorySting, effect); break;
                case "marine_roll": library.roll = Fill(library.roll, effect); break;
                case "shove": library.shove = Fill(library.shove, effect); break;
                case "mg_brace": library.brace = Fill(library.brace, effect); break;
                case "fire_line": library.fireLine = Fill(library.fireLine, effect); break;
                case "ship_landing": library.shipLanding = Fill(library.shipLanding, effect); break;
                case "spitter_windup": Alien("Spitter", a => a.windupSound = Fill(a.windupSound, effect)); break;
                case "spitter_spit": Alien("Spitter", a => a.specialSound = Fill(a.specialSound, effect)); break;
                case "acid_splash": Alien("Spitter", a => a.splashSound = Fill(a.splashSound, effect)); break;
                case "spitter_death": Alien("Spitter", a => a.deathSound = Fill(a.deathSound, effect)); break;
                case "spitter_move": Alien("Spitter", a => a.moveSound = Fill(a.moveSound, effect)); break;
                case "leaper_windup": Alien("Leaper", a => a.windupSound = Fill(a.windupSound, effect)); break;
                case "leaper_leap": Alien("Leaper", a => a.specialSound = Fill(a.specialSound, effect)); break;
                case "leaper_attack": Alien("Leaper", a => a.attackSound = Fill(a.attackSound, effect)); break;
                case "leaper_death": Alien("Leaper", a => a.deathSound = Fill(a.deathSound, effect)); break;
                case "leaper_move": Alien("Leaper", a => a.moveSound = Fill(a.moveSound, effect)); break;
                case "snatcher_grab": Alien("Snatcher", a => a.grabSound = Fill(a.grabSound, effect)); break;
                case "snatcher_death": Alien("Snatcher", a => a.deathSound = Fill(a.deathSound, effect)); break;
                case "rifle_shot": Weapon("Rifle", w => w.fireSound = Fill(w.fireSound, effect)); break;
                case "shotgun_shot": Weapon("Shotgun", w => w.fireSound = Fill(w.fireSound, effect)); break;
                case "machinegun_shot": Weapon("MachineGun", w => w.fireSound = Fill(w.fireSound, effect)); break;
                case "flamethrower_loop": Weapon("Flamethrower", w => w.fireLoop = Fill(w.fireLoop, effect)); break;
                case "runner_attack": Alien("Runner", a => a.attackSound = Fill(a.attackSound, effect)); break;
                case "runner_death": Alien("Runner", a => a.deathSound = Fill(a.deathSound, effect)); break;
                case "crawler_attack": Alien("Crawler", a => a.attackSound = Fill(a.attackSound, effect)); break;
                case "crawler_death": Alien("Crawler", a => a.deathSound = Fill(a.deathSound, effect)); break;
                case "brute_attack": Alien("Brute", a => a.attackSound = Fill(a.attackSound, effect)); break;
                case "brute_death": Alien("Brute", a => a.deathSound = Fill(a.deathSound, effect)); break;
                case "runner_move": Alien("Runner", a => a.moveSound = Fill(a.moveSound, effect)); break;
                case "crawler_move": Alien("Crawler", a => a.moveSound = Fill(a.moveSound, effect)); break;
                case "brute_move": Alien("Brute", a => a.moveSound = Fill(a.moveSound, effect)); break;
                case "snatcher_move": Alien("Snatcher", a => a.moveSound = Fill(a.moveSound, effect)); break;
                case "swarm_loop": library.swarm = Fill(library.swarm, effect); break;
            }
        }

        static AudioClip Music(string id) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{MusicFolder}/{id}.mp3");

        static T Fill<T>(T current, T value) where T : Object => current != null ? current : value;

        static void Weapon(string asset, System.Action<WeaponData> set) => Edit($"Assets/Data/Weapons/{asset}.asset", set);
        static void Alien(string asset, System.Action<AlienData> set) => Edit($"Assets/Data/Aliens/{asset}.asset", set);

        static void Edit<T>(string path, System.Action<T> set) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                Debug.LogWarning($"Sound setup: {path} not found.");
                return;
            }
            set(asset);
            EditorUtility.SetDirty(asset);
        }
    }
}
