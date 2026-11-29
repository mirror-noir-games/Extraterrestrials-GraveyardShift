using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GraveyardShift.Aliens;
using GraveyardShift.Marines;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// The campaign sim's command-line options for tuning experiments without a rebuild, and what it measures each
    /// night besides the result:
    /// -simset "Brute.maxHealth=630;Brute.provokeDamage=0" (AlienData fields, by asset name),
    /// -simspawn "Brutes=0.5" (multiplies a spawner's rate, by spawner name),
    /// -simpacing "10.horde=3;10.hordeMaxAlive=150" (a night's NightPacing fields, by night number),
    /// -simcunning 0.8 (every night's alien cunning, AlienRouting), -simrouting "flankShare=0.6;crowd.y=2" (AlienRouting.Settings
    /// fields, a Vector2's x or y after a dot),
    /// -simroutemap "map{night}.png" (tonight's routing maps as a picture, AlienRouting.SaveMaps),
    /// -simtrace generator (logs what each marine is doing while the generator is being hit),
    /// -simtrace escort (every 5 s, each Bruiser's escort ring: how many, how far from their places, health),
    /// -simsettings "darkSight=1;hazardPay=0;flarePackCost=20" (CampaignSettings fields: prices, moon light, power cuts...),
    /// -simweapon "Rifle.damage=12" (WeaponData fields, by asset name),
    /// -simmoon full|none|0.5,0.4 (every night's moon: brightness, then when it sets as a share of the night),
    /// -simpowercut 0|7|6,9 (no power cuts, or on these nights, instead of rolled ones),
    /// -simmopup 20 (the most seconds the dawn mop-up lasts),
    /// -simflares 0 (the AI throws no flares and the shopper buys none; read in MarineAI and CampaignSim).
    /// </summary>
    public static class SimOptions
    {
        public static string Arg(string name, string fallback)
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        /// <summary>-simset, on the loaded AlienData assets (float, int or bool fields). Again after each scene reload:
        /// unloaded assets come back from disk with their saved values.</summary>
        public static void ApplyAlienOverrides()
        {
            foreach (var part in Arg("-simset", "").Split(';'))
            {
                var kv = part.Split('=');
                var key = kv[0].Trim().Split('.');
                if (kv.Length != 2 || key.Length != 2)
                {
                    continue;
                }
                foreach (var data in Resources.FindObjectsOfTypeAll<AlienData>())
                {
                    var field = data.name == key[0] ? typeof(AlienData).GetField(key[1]) : null;
                    if (field == null)
                    {
                        continue;
                    }
                    object value = field.FieldType == typeof(float) ? float.Parse(kv[1], CultureInfo.InvariantCulture)
                        : field.FieldType == typeof(int) ? int.Parse(kv[1]) : (object)bool.Parse(kv[1]);
                    field.SetValue(data, value);
                }
            }
        }

        /// <summary>Sets a float, int or bool field by name; false if there's no such field.</summary>
        static bool SetField(object target, string name, string value)
        {
            var field = target.GetType().GetField(name);
            if (field == null)
            {
                Debug.LogWarning($"[SimOptions] no field {target.GetType().Name}.{name}");
                return false;
            }
            object parsed = field.FieldType == typeof(float) ? float.Parse(value, CultureInfo.InvariantCulture)
                : field.FieldType == typeof(int) ? int.Parse(value)
                : field.FieldType == typeof(bool) ? bool.Parse(value) : null;
            if (parsed == null)
            {
                Debug.LogWarning($"[SimOptions] {target.GetType().Name}.{name} isn't a float, int or bool");
                return false;
            }
            field.SetValue(target, parsed);
            return true;
        }

        /// <summary>-simsettings, -simmoon and -simweapon, on the campaign settings and the loaded weapons. Again after
        /// each scene reload, like -simset.</summary>
        public static void ApplySettingsOverrides(Campaign.CampaignSettings settings)
        {
            foreach (var part in Arg("-simsettings", "").Split(';'))
            {
                var kv = part.Split('=');
                if (kv.Length == 2)
                {
                    SetField(settings, kv[0].Trim(), kv[1].Trim());
                }
            }
            string moon = Arg("-simmoon", "");
            if (moon.Length > 0 && settings.moons != null)
            {
                var values = moon == "full" ? new[] { 1f, 1f } : moon == "none" ? new[] { 0f, 0f }
                    : System.Array.ConvertAll(moon.Split(','), v => float.Parse(v, CultureInfo.InvariantCulture));
                foreach (var m in settings.moons)
                {
                    m.brightness = values[0];
                    m.setsAt = values.Length > 1 ? values[1] : 1f;
                }
            }
            foreach (var part in Arg("-simweapon", "").Split(';'))
            {
                var kv = part.Split('=');
                var key = kv[0].Trim().Split('.');
                if (kv.Length != 2 || key.Length != 2)
                {
                    continue;
                }
                foreach (var weapon in Resources.FindObjectsOfTypeAll<Combat.WeaponData>())
                {
                    if (weapon.name == key[0])
                    {
                        SetField(weapon, key[1], kv[1].Trim());
                    }
                }
            }
        }

        /// <summary>-simpowercut, on a new campaign: no power cuts ("0") or these nights, instead of rolling them.</summary>
        public static void ApplyPowerCuts(Campaign.CampaignState state)
        {
            string nights = Arg("-simpowercut", "");
            if (nights.Length == 0)
            {
                return;
            }
            state.powerCutNights = new List<int>();
            foreach (var n in nights.Split(','))
            {
                if (int.TryParse(n, out int night) && night > 0)
                {
                    state.powerCutNights.Add(night);
                }
            }
            state.powerCutsRolled = true;
        }

        public static bool Flares => Arg("-simflares", "1") != "0";

        /// <summary>-simmopup 20: the most seconds the dawn mop-up lasts (NightController.MopUpSeconds, 75 by default).</summary>
        public static void ApplyMopUp() =>
            NightController.MopUpSeconds = float.Parse(Arg("-simmopup", NightController.DefaultMopUpSeconds.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);

        /// <summary>-simspawn; call after the night starts (the night sets the spawners' multipliers).</summary>
        public static void ApplySpawnOverrides()
        {
            foreach (var part in Arg("-simspawn", "").Split(';'))
            {
                var kv = part.Split('=');
                foreach (var spawner in kv.Length == 2 ? Object.FindObjectsByType<AlienSpawner>(FindObjectsInactive.Include) : new AlienSpawner[0])
                {
                    if (spawner.name == kv[0].Trim())
                    {
                        spawner.SpawnMultiplier *= float.Parse(kv[1], CultureInfo.InvariantCulture);
                    }
                }
            }
        }

        /// <summary>-simpacing; call before the night starts (its plan is laid out then).</summary>
        public static void ApplyPacingOverrides()
        {
            foreach (var part in Arg("-simpacing", "").Split(';'))
            {
                var kv = part.Split('=');
                var key = kv[0].Trim().Split('.');
                if (kv.Length != 2 || key.Length != 2)
                {
                    continue;
                }
                var field = typeof(NightPacing.Night).GetField(key[1]);
                if (field == null)
                {
                    continue;
                }
                foreach (var pacing in Resources.FindObjectsOfTypeAll<NightPacing>())
                {
                    field.SetValue(pacing.For(int.Parse(key[0])), field.FieldType == typeof(int) ? int.Parse(kv[1])
                        : (object)float.Parse(kv[1], CultureInfo.InvariantCulture));
                }
            }
        }

        /// <summary>-simcunning and -simrouting; call before the night starts.</summary>
        public static void ApplyRoutingOverrides()
        {
            AlienRouting.CunningOverride = float.Parse(Arg("-simcunning", "-1"), CultureInfo.InvariantCulture);
            foreach (var part in Arg("-simrouting", "").Split(';'))
            {
                var kv = part.Split('=');
                if (kv.Length != 2)
                {
                    continue;
                }
                var key = kv[0].Trim().Split('.');
                float value = float.Parse(kv[1], CultureInfo.InvariantCulture);
                var field = typeof(AlienRouting.Settings).GetField(key[0]);
                if (field == null)
                {
                    continue;
                }
                foreach (var pacing in Resources.FindObjectsOfTypeAll<NightPacing>())
                {
                    var settings = pacing.routing;
                    if (field.FieldType == typeof(Vector2) && key.Length == 2)
                    {
                        var v = (Vector2)field.GetValue(settings);
                        if (key[1] == "x") v.x = value; else v.y = value;
                        field.SetValue(settings, v);
                    }
                    else if (field.FieldType == typeof(int))
                    {
                        field.SetValue(settings, Mathf.RoundToInt(value));
                    }
                    else if (field.FieldType == typeof(float))
                    {
                        field.SetValue(settings, value);
                    }
                }
            }
        }

        /// <summary>The routing stats of the night just played: wave plans, entries through the fence by side, share of time in alleys.</summary>
        public static string RoutePlans() => string.Join(" ", AlienRouting.PlansTonight);
        public static string RouteEntries() =>
            $"N{AlienRouting.EntriesBySide[0]} E{AlienRouting.EntriesBySide[1]} S{AlienRouting.EntriesBySide[2]} W{AlienRouting.EntriesBySide[3]}";

        /// <summary>Damage on the generator ("G") and the shelter ("S") by alien kind, since the night started.</summary>
        static readonly Dictionary<string, float> s_blows = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Track() => Alien.BlowLanded += (data, target, damage) =>
        {
            string on = Generator.Instance != null && target == Generator.Instance.Health ? "G"
                : Shelter.Instance != null && target == Shelter.Instance.Health ? "S" : null;
            if (on != null)
            {
                string key = on + data.name;
                s_blows[key] = (s_blows.TryGetValue(key, out float d) ? d : 0f) + damage;
            }
        };

        public static void StartNight()
        {
            s_blows.Clear();
            s_nextTrace = 0f;
            string maps = Arg("-simroutemap", "");
            if (maps.Length > 0)
            {
                AlienRouting.SaveMaps(maps.Replace("{night}", (Campaign.CampaignState.Current?.night ?? 0).ToString()));
            }
        }

        /// <summary>"Brute:300 Runner:120": tonight's damage on the generator ('G') or the shelter ('S'), biggest first.</summary>
        public static string Blows(char on)
        {
            var parts = new List<KeyValuePair<string, float>>();
            foreach (var kv in s_blows)
            {
                if (kv.Key[0] == on)
                {
                    parts.Add(kv);
                }
            }
            parts.Sort((a, b) => b.Value.CompareTo(a.Value));
            return string.Join(" ", parts.ConvertAll(kv => kv.Key.Substring(1) + ":" + kv.Value.ToString("0")));
        }

        static float s_nextTrace;

        static void TraceEscorts(int night, float gameTime)
        {
            if (gameTime < s_nextTrace)
            {
                return;
            }
            s_nextTrace = gameTime + 5f;
            foreach (var bruiser in Alien.Active)
            {
                if (!bruiser.isActiveAndEnabled || bruiser.Data == null || bruiser.Data.escortKind == null)
                {
                    continue;
                }
                int ring = 0;
                float off = 0f, hp = 0f;
                foreach (var escort in Alien.Active)
                {
                    if (escort.isActiveAndEnabled && escort.Leader == bruiser)
                    {
                        ring++;
                        hp += escort.Health.Current;
                        off += Vector2.Distance(escort.Position, bruiser.Position);
                    }
                }
                Debug.Log($"[SimTrace] n{night} t={gameTime:0} bruiser hp={bruiser.Health.Current:0} at=({bruiser.Position.x:0},{bruiser.Position.y:0}) "
                    + $"escorts={ring} meanDist={(ring > 0 ? off / ring : 0f):0.0} escortHp={hp:0} target={bruiser.DebugTarget.Replace(' ', '_')} gap={bruiser.TargetGap:0.0} vel={bruiser.GetComponent<Rigidbody2D>().linearVelocity.magnitude:0.0}");
            }
        }

        /// <summary>-simtrace generator: every 4 s while the generator is being hit, who is doing what and what's at it.</summary>
        public static void Trace(int night, float gameTime)
        {
            if (Arg("-simtrace", "") == "escort")
            {
                TraceEscorts(night, gameTime);
                return;
            }
            var generator = Generator.Instance;
            if (Arg("-simtrace", "") != "generator" || gameTime < s_nextTrace || generator == null
                || Time.time - Sound.StructureAlarm.LastHitAt(generator.transform) >= 1f)
            {
                return;
            }
            s_nextTrace = gameTime + 4f;
            var line = new StringBuilder($"[SimTrace] n{night} t={gameTime:0} gen={generator.Health.Current:0}");
            var squad = Object.FindAnyObjectByType<Squad>();
            foreach (var m in squad != null ? squad.Members : (IReadOnlyList<Marine>)new List<Marine>())
            {
                var ai = m.GetComponent<MarineAI>();
                line.Append($" | {m.DisplayName} {(m.Health.IsDead ? "DEAD" : ai.StatusText)} d={Vector2.Distance(m.Position, generator.transform.position):0} {ai.DebugState}");
            }
            foreach (var alien in Alien.Active)
            {
                if (alien.isActiveAndEnabled && Vector2.Distance(alien.transform.position, generator.transform.position) < 4f)
                {
                    line.Append($" | {alien.Data.name} hp={alien.Health.Current:0}");
                }
            }
            Debug.Log(line.ToString());
        }
    }
}
