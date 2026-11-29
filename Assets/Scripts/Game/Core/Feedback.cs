using System.Collections.Generic;
using GraveyardShift.Marines;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GraveyardShift
{
    /// <summary>
    /// Screen shake, gamepad rumble and the red hurt flash, per player: explosions, Bruiser blows and Hopper landings
    /// shake the view of players near them, a player's marine being hurt shakes and flashes their view toward the
    /// hit, and firing gives their pad a light rumble. Shake is in whole pixels (the camera is pixel perfect) and only
    /// moves that player's camera in split screen. Created at startup; needs nothing in the scene. Both can be turned
    /// off in the settings (<see cref="GameSettings.ScreenShake"/>, <see cref="GameSettings.Rumble"/>).
    /// </summary>
    public class Feedback : MonoBehaviour
    {
        const int Players = 2;
        /// <summary>The largest shake, in world units (16 pixels a unit).</summary>
        const float MaxShake = 0.5f;
        /// <summary>Trauma lost per second; the shake is trauma squared, so it falls off quickly.</summary>
        const float TraumaDecay = 2.6f;
        const float RumbleDecay = 7f;
        const float HurtFlashSeconds = 0.45f;

        static Feedback s_instance;

        readonly float[] _trauma = new float[Players];
        readonly float[] _low = new float[Players], _high = new float[Players];
        readonly float[] _sentLow = new float[Players], _sentHigh = new float[Players];
        readonly Gamepad[] _pads = new Gamepad[Players];
        readonly float[] _hurtAt = { float.NegativeInfinity, float.NegativeInfinity };
        readonly float[] _hurtStrength = new float[Players];
        readonly Vector2[] _hurtFrom = new Vector2[Players];
        float _seed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create()
        {
            var go = new GameObject("Feedback");
            DontDestroyOnLoad(go);
            s_instance = go.AddComponent<Feedback>();
            s_instance._seed = Random.value * 100f;
            Combat.ProjectilePool.Exploded += (at, radius) => Impact(at, Mathf.Clamp(0.35f + radius * 0.12f, 0.4f, 0.8f), 14f);
        }

        // ---------- Events ----------

        /// <summary>A blow in the world (an explosion, a Bruiser hit, a landing): shakes and rumbles the players near it.</summary>
        public static void Impact(Vector2 at, float strength, float radius = 10f)
        {
            if (s_instance == null)
            {
                return;
            }
            foreach (var player in PlayerMarineInput.All)
            {
                if (player.Marine == null || player.Index >= Players)
                {
                    continue;
                }
                float falloff = 1f - Mathf.Clamp01(((Vector2)player.Marine.Position - at).magnitude / radius);
                if (falloff <= 0f)
                {
                    continue;
                }
                s_instance.AddTrauma(player.Index, strength * falloff);
                s_instance.AddRumble(player.Index, strength * falloff, strength * falloff * 0.6f);
            }
        }

        /// <summary>A player's marine was hurt: a shake, a thump on their pad and a red flash toward the hit.</summary>
        public static void Hurt(Marine marine, float amount)
        {
            if (s_instance == null || marine.ControlledBy < 0 || marine.ControlledBy >= Players)
            {
                return;
            }
            int i = marine.ControlledBy;
            float strength = Mathf.Clamp(amount / Mathf.Max(1f, marine.Health.Max) * 4f, 0.25f, 1f);
            s_instance.AddTrauma(i, 0.25f + strength * 0.25f);
            s_instance.AddRumble(i, 0.3f + strength * 0.4f, 0.2f + strength * 0.3f);
            // Hits close together keep the strongest flash.
            s_instance._hurtStrength[i] = Time.time - s_instance._hurtAt[i] < 0.2f ? Mathf.Max(strength, s_instance._hurtStrength[i]) : strength;
            s_instance._hurtAt[i] = Time.time;
            s_instance._hurtFrom[i] = HitDirection(marine);
        }

        /// <summary>A player's marine fired a shot: a light rumble, stronger for heavy shots like the shotgun's.</summary>
        public static void Fired(Marine marine, Combat.WeaponData weapon)
        {
            if (s_instance == null || weapon == null || marine.ControlledBy < 0 || marine.ControlledBy >= Players)
            {
                return;
            }
            float punch = Mathf.Clamp01(weapon.damage * weapon.pellets / 70f);
            s_instance.AddRumble(marine.ControlledBy, 0.05f + punch * 0.45f, 0.12f + punch * 0.4f);
        }

        // ---------- Read by the cameras and the HUD ----------

        /// <summary>This frame's camera offset for a player, in whole pixels (zero with shake off).</summary>
        public static Vector2 ShakeOffset(int player)
        {
            if (s_instance == null || player < 0 || player >= Players || !GameSettings.ScreenShake || Time.timeScale <= 0f)
            {
                return Vector2.zero;
            }
            float shake = s_instance._trauma[player] * s_instance._trauma[player] * MaxShake;
            if (shake <= 0.001f)
            {
                return Vector2.zero;
            }
            float t = Time.time * 30f;
            float seed = s_instance._seed + player * 17f;
            var offset = new Vector2(Mathf.PerlinNoise(seed, t) * 2f - 1f, Mathf.PerlinNoise(seed + 5f, t) * 2f - 1f) * shake;
            return new Vector2(Mathf.Round(offset.x * 16f), Mathf.Round(offset.y * 16f)) / 16f;
        }

        /// <summary>
        /// How strong a player's red hurt flash is now (0 to 1), and the direction the hit came from (zero: all round).
        /// </summary>
        public static float HurtFlash(int player, out Vector2 from)
        {
            from = Vector2.zero;
            if (s_instance == null || player < 0 || player >= Players)
            {
                return 0f;
            }
            float t = (Time.time - s_instance._hurtAt[player]) / HurtFlashSeconds;
            if (t < 0f || t >= 1f)
            {
                return 0f;
            }
            from = s_instance._hurtFrom[player];
            return (1f - t) * (1f - t) * (0.5f + 0.5f * s_instance._hurtStrength[player]);
        }

        // ---------- Inner workings ----------

        /// <summary>Where the nearest alien is from the marine (the likely attacker), or zero if none is close.</summary>
        static Vector2 HitDirection(Marine marine)
        {
            Vector2 best = Vector2.zero;
            float bestDistance = 3.5f;
            foreach (var alien in Aliens.Alien.Active)
            {
                Vector2 to = (Vector2)alien.transform.position - marine.Position;
                float d = to.magnitude;
                if (d < bestDistance && d > 0.01f)
                {
                    bestDistance = d;
                    best = to / d;
                }
            }
            return best;
        }

        void AddTrauma(int player, float amount) => _trauma[player] = Mathf.Min(1f, _trauma[player] + amount);

        void AddRumble(int player, float low, float high)
        {
            _low[player] = Mathf.Min(1f, Mathf.Max(_low[player], low));
            _high[player] = Mathf.Min(1f, Mathf.Max(_high[player], high));
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool paused = Time.timeScale <= 0f || AudioListener.pause;
            for (int i = 0; i < Players; i++)
            {
                if (!paused)
                {
                    _trauma[i] = Mathf.Max(0f, _trauma[i] - TraumaDecay * dt);
                    _low[i] = Mathf.Max(0f, _low[i] - RumbleDecay * dt);
                    _high[i] = Mathf.Max(0f, _high[i] - RumbleDecay * 1.5f * dt);
                }
                var pad = PadOf(i);
                if (pad != _pads[i])
                {
                    // The pad changed (joined, left, or switched from the mouse): stop the old one.
                    _pads[i]?.SetMotorSpeeds(0f, 0f);
                    _pads[i] = pad;
                    _sentLow[i] = _sentHigh[i] = -1f;
                }
                bool on = pad != null && !paused && GameSettings.Rumble;
                float low = on ? _low[i] : 0f, high = on ? _high[i] : 0f;
                if (pad != null && (Mathf.Abs(low - _sentLow[i]) > 0.02f || Mathf.Abs(high - _sentHigh[i]) > 0.02f || (low == 0f && _sentLow[i] != 0f)))
                {
                    pad.SetMotorSpeeds(low, high);
                    _sentLow[i] = low;
                    _sentHigh[i] = high;
                }
            }
        }

        static Gamepad PadOf(int index)
        {
            foreach (var player in PlayerMarineInput.All)
            {
                if (player.Index == index && player.Marine != null && player.Input != null)
                {
                    return player.Input.Gamepad;
                }
            }
            return null;
        }

        void OnApplicationQuit() => InputSystem.ResetHaptics();

        void OnDisable() => InputSystem.ResetHaptics();
    }
}
