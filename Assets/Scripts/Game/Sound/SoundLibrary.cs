using UnityEngine;

namespace GraveyardShift.Sound
{
    /// <summary>
    /// The music, and the sounds that don't belong to a weapon or alien type. Loaded from Resources/SoundLibrary by GameAudio.
    /// Weapon shots are on each WeaponData, alien attacks and deaths on each AlienData.
    /// </summary>
    [CreateAssetMenu(menuName = "Graveyard Shift/Sound Library", fileName = "SoundLibrary")]
    public class SoundLibrary : ScriptableObject
    {
        public SoundEffect reload;
        public SoundEffect grenadeLaunch;
        public SoundEffect explosion;
        public SoundEffect turretShot;
        [Tooltip("Far-off alien calls from outside the fence now and then during a night.")]
        public SoundEffect alienCall;
        public Vector2 alienCallInterval = new(7f, 18f);
        public SoundEffect generatorHum;
        [Tooltip("A low swarm ambience during the night, louder the more aliens are near the camera.")]
        public SoundEffect swarm;
        [Tooltip("How many aliens within SwarmRadius of the camera make the swarm ambience play at full volume.")]
        public int swarmFullCount = 20;
        [Tooltip("Crackle looped at every fire on the map.")]
        public SoundEffect fire;
        [Tooltip("A marine radioing for help, played from their direction.")]
        public SoundEffect alarmHelp;
        [Tooltip("The shelter or generator under attack.")]
        public SoundEffect alarmStructure;
        [Tooltip("A Grabber grabbed a colonist, played from its direction.")]
        public SoundEffect alarmAbduction;
        [Tooltip("A short fanfare when a night is won, as the night music fades (played at the music volume).")]
        public SoundEffect victorySting;
        [Tooltip("A marine's dive roll.")]
        public SoundEffect roll;
        [Tooltip("A marine's rifle-butt shove.")]
        public SoundEffect shove;
        [Tooltip("The machine gun bracing (upgrade II).")]
        public SoundEffect brace;
        [Tooltip("The flamethrower spraying a fire line (upgrade II).")]
        public SoundEffect fireLine;
        [Tooltip("The evacuation ship landing, under the ending's first picture.")]
        public SoundEffect shipLanding;
        public float alarmStructureCooldown = 8f;

        [Header("Menus")]
        public SoundEffect uiMove;
        public SoundEffect uiConfirm;
        public SoundEffect uiBack;
        public SoundEffect uiPage;
        [Tooltip("Anything bought on the day shift.")]
        public SoundEffect uiBuy;
        [Tooltip("Can't afford it, or it's locked.")]
        public SoundEffect uiDenied;

        [Header("Fight")]
        public SoundEffect hitAlien;
        public SoundEffect hitWall;
        [Tooltip("The trigger pulled with no ammo left.")]
        public SoundEffect dryFire;
        public SoundEffect weaponSwap;
        [Tooltip("A grenade landing, just before it goes off.")]
        public SoundEffect grenadeBounce;
        [Tooltip("Once a night, when the squad's ammo drops below lowAmmoAt.")]
        public SoundEffect lowAmmo;
        public int lowAmmoAt = 300;
        public SoundEffect marineHurt;
        public SoundEffect marineDeath;
        [Tooltip("Loops while your marine is below heartbeatBelow health.")]
        public SoundEffect heartbeat;
        [Range(0f, 1f)] public float heartbeatBelow = 0.3f;
        public SoundEffect alienHurt;

        [Header("Burrows and the colony")]
        [Tooltip("Loops at a Crawler while it digs.")]
        public SoundEffect crawlerDig;
        public SoundEffect burrowEmerge;
        public SoundEffect burrowCollapse;
        public SoundEffect shelterHit;
        public SoundEffect generatorDamage;
        public SoundEffect generatorDown;
        [Tooltip("The generator blowing up (it stays down until it's rebuilt on the day shift).")]
        public SoundEffect generatorExplode;
        public SoundEffect lightFlicker;
        public SoundEffect turretBuild;
        public SoundEffect turretDestroyed;

        [Header("Side tasks")]
        public SoundEffect supplyLand;
        public SoundEffect supplyPickup;
        public SoundEffect supplyDrop;
        public SoundEffect supplyDelivered;
        public SoundEffect colonistsFound;
        public SoundEffect breakerTrip;
        public SoundEffect breakerReset;

        [Header("Dark nights")]
        [Tooltip("A flare struck and thrown, and the hiss it makes while it burns (a loop).")]
        public SoundEffect flareIgnite;
        public SoundEffect flareBurn;
        [Tooltip("The whole colony's power cutting out, and coming back.")]
        public SoundEffect powerDown;
        public SoundEffect powerUp;

        [Header("Colony ambience")]
        [Tooltip("Sparks spitting from the generator or a junction box while the generator is hurt.")]
        public SoundEffect sparks;
        [Tooltip("A roof fan or scrubber's hum, looped at each one; it fades with the fan's speed.")]
        public SoundEffect fanHum;
        [Tooltip("Steam hissing out of a vent grate.")]
        public SoundEffect ventHiss;
        [Tooltip("A windsock flapping, looped in rain and storms.")]
        public SoundEffect windsockFlutter;

        [Header("Night moments and ambience")]
        public SoundEffect nightStart;
        public SoundEffect waveSiren;
        public SoundEffect hordeHorn;
        public SoundEffect defeatSting;
        public SoundEffect nightAmbience;
        public SoundEffect dayAmbience;

        [Header("Music")]
        [Tooltip("Title and day shift.")]
        public AudioClip dayMusic;
        [Tooltip("Night, while few aliens are about.")]
        public AudioClip nightTense;
        [Tooltip("Night, while a handful of aliens are attacking.")]
        public AudioClip nightCombat;
        [Tooltip("Night, once the swarm builds.")]
        public AudioClip nightIntense;
        [Tooltip("The title screen, after the studio card.")]
        public AudioClip titleMusic;
        [Tooltip("After a lost night (SHIFT FAILED).")]
        public AudioClip gameOverMusic;
        [Tooltip("The campaign won: the evacuation.")]
        public AudioClip evacuationMusic;
        [Range(0f, 1f)] public float musicVolume = 0.5f;
        [Header("Radio ducking")]
        [Tooltip("Effects and ambience while a radio line plays, as a share of their volume (0.56 is 5 dB down), so the line is heard over a fight.")]
        [Range(0f, 1f)] public float radioDuck = 0.56f;
        [Tooltip("The music while a radio line plays (0.7 is 3 dB down).")]
        [Range(0f, 1f)] public float radioDuckMusic = 0.7f;
        [Tooltip("Seconds to go down when a line starts.")]
        public float radioDuckIn = 0.15f;
        [Tooltip("Seconds to come back up after a line ends.")]
        public float radioDuckOut = 0.6f;
        [Tooltip("Aliens alive at once that switch the night from the tense to the combat track.")]
        public int combatAt = 8;
        [Tooltip("Back from the combat to the tense track once fewer than this are alive for a while.")]
        public int quietBelow = 4;
        [Tooltip("Aliens alive at once that switch the night to the intense track.")]
        public int intenseAt = 30;
        [Tooltip("Back from the intense to the combat track once fewer than this are alive for a while.")]
        public int calmBelow = 18;
    }
}
