using GraveyardShift.Sound;
using UnityEngine;

namespace GraveyardShift.Aliens
{
    [CreateAssetMenu(menuName = "Graveyard Shift/Alien", fileName = "Alien")]
    public class AlienData : ScriptableObject
    {
        public float maxHealth = 20f;
        public float moveSpeed = 4.2f;
        [Tooltip("Each alien's speed is randomised by up to this fraction, so a swarm doesn't move in lockstep.")]
        [Range(0f, 0.5f)] public float speedVariance = 0.15f;
        public float acceleration = 20f;
        public float damage = 8f;
        [Tooltip("Share of its damage a blow does to the shelter and the generator (1 = full). Lets a swarm of small aliens wear the buildings down slowly while Bruisers stay the real threat to them.")]
        [Range(0f, 1f)] public float buildingDamage = 1f;
        [Tooltip("Gap between the alien's edge and its target's edge at which it can attack.")]
        public float attackRange = 0.3f;
        public float attackCooldown = 0.8f;
        [Tooltip("Within this distance an alien goes for a marine instead of the shelter.")]
        public float aggroRange = 10f;
        [Tooltip("Ignores marines and goes for the nearest structure: turrets, the generator, the shelter.")]
        public bool targetsStructures;
        [Tooltip("With no marine in range, goes for whichever is nearer, the shelter or the generator (otherwise the shelter).")]
        public bool nearerBuilding;
        [Tooltip("A structure-hunter turns on a marine who deals this much damage to it within the window below (0 = never).")]
        public float provokeDamage;
        public float provokeWindow = 4f;
        [Tooltip("Only a marine within this distance (cells) provokes it; shots from further away don't count (0 = any range).")]
        public float provokeRange;
        [Tooltip("How long it chases the marine who provoked it.")]
        public float provokeSeconds = 6f;
        [Header("Routing")]
        [Tooltip("How much of the night's route personality it follows (AlienRouting): 0 = always the shortest way, 1 = as tuned, more = wanders wider.")]
        [Range(0f, 2f)] public float routeVariety = 1f;
        [Tooltip("-1 keeps to the streets, 0 doesn't mind, 1 seeks the alleys between buildings (scaled by the night's cunning).")]
        [Range(-1f, 1f)] public float alleyPreference;
        [Header("Escort")]
        [Tooltip("Aliens that come with each one and ring it like a shield, moving with it and hitting what it hits (none = no escort).")]
        public AlienData escortKind;
        [Tooltip("The first night it brings an escort.")]
        public int escortFromNight = 5;
        [Tooltip("Escorts on that first night; one more each night after it, up to the most below.")]
        public int escortCount = 4;
        public int escortMaxCount = 8;
        [Tooltip("Gap between this alien's edge and its escorts' ring (cells).")]
        public float escortGap = 0.35f;
        [Tooltip("A Grabber: ignores marines, grabs a colonist at the shelter and runs for the nearest gate or vent.")]
        public bool snatcher;
        [Tooltip("A Crawler: some of them stop inside the fence and dig a burrow (BurrowManager).")]
        public bool digs;
        [Tooltip("Played when a Grabber grabs a colonist.")]
        public SoundEffect grabSound;

        [Tooltip("Shown once, the first time one comes near the player's marine on the night this alien first appears (empty: none).")]
        [TextArea] public string firstSightingHint;

        public enum Special { None, Spit, Leap }

        [Header("Special attack (Spitters, Leapers)")]
        [Tooltip("Spit: stops, rears up and spits a slow acid glob that leaves a puddle. Leap: crouches, shakes, then jumps at the marine.")]
        public Special special;
        [Tooltip("Starts the special when a marine is this close (and in plain sight).")]
        public float specialRange = 7f;
        [Tooltip("The warning before it: rearing up / crouching, so a marine can roll away.")]
        public float windup = 0.6f;
        public float specialCooldown = 3f;
        [Tooltip("Damage of the glob's direct hit, or of the leap's landing.")]
        public float specialDamage = 15f;
        [Tooltip("Spit: the glob's speed. Leap: the jump's speed.")]
        public float specialSpeed = 7f;
        [Tooltip("Leap: how close to the landing spot a marine is hit.")]
        public float leapHitRadius = 0.8f;
        [Tooltip("Leap: standing still, dazed, after landing.")]
        public float recover = 0.8f;
        [Tooltip("Spit: the acid puddle the glob leaves.")]
        public float puddleRadius = 0.9f;
        public float puddleSeconds = 3f;
        public float puddleDamagePerSecond = 12f;
        public Sprite globSprite;
        public Sprite puddleSprite;
        [Tooltip("Played when the wind-up starts (a hiss, a growl).")]
        public SoundEffect windupSound;
        [Tooltip("Played when it spits or jumps.")]
        public SoundEffect specialSound;
        [Tooltip("Spit: the glob splashing down.")]
        public SoundEffect splashSound;

        [Header("Sound")]
        public SoundEffect attackSound;
        public SoundEffect deathSound;
        [Tooltip("Footsteps or skittering, played now and then while it moves (only a few at once, so nearby ones are heard).")]
        public SoundEffect moveSound;
        [Tooltip("Seconds between one alien's movement sounds (random in this range).")]
        public Vector2 moveSoundInterval = new(2.5f, 6f);
    }
}
