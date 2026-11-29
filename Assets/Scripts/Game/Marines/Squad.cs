using System.Collections.Generic;
using UnityEngine;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// The marines on shift tonight. Spawns them at their posts and moves the player's control between them:
    /// Shift / RB goes to whoever is calling for help (otherwise the next marine), LB to the previous one, 1-3 picks
    /// one directly. When the controlled marine falls, control moves to a survivor.
    /// </summary>
    public class Squad : MonoBehaviour
    {
        [SerializeField] Marine _marinePrefab;
        [SerializeField] PlayerMarineInput _player;
        [SerializeField] Post[] _posts;
        [Tooltip("Marine sprites; each marine keeps the same one every night, picked from their name. Empty uses tints.")]
        [SerializeField] Sprite[] _looks;
        [Tooltip("Where each look's gun barrel ends (body space, one per look), for the muzzle and its flash. Read from the sprites by the scene builder.")]
        [SerializeField] Vector2[] _muzzles;
        [Tooltip("Each look's dive-roll frames, one look after another (_rollFrameCount each, in the order of _looks).")]
        [SerializeField] Sprite[] _rollFrames;
        [SerializeField] int _rollFrameCount;
        [Tooltip("Each look's death frames, like the roll frames (_deathFrameCount each).")]
        [SerializeField] Sprite[] _deathFrames;
        [SerializeField] int _deathFrameCount;

        static readonly Color[] s_tints = { Color.white, new(0.75f, 0.85f, 1f), new(1f, 0.85f, 0.65f) };

        readonly List<Marine> _members = new();

        public IReadOnlyList<Marine> Members => _members;
        public IReadOnlyList<Post> Posts => _posts;
        public Marine Controlled => _player.Marine;

        public Marine Spawn(string displayName, float health, int postIndex, float maxHealth = 0f, int look = -1)
        {
            var post = _posts[Mathf.Clamp(postIndex, 0, _posts.Length - 1)];
            var marine = Instantiate(_marinePrefab, post.Position, Quaternion.identity);
            // A fixed look for this name when there is one (CampaignSettings.looks), otherwise one from the name.
            var sprite = _looks != null && look >= 0 && look < _looks.Length ? _looks[look] : LookFor(displayName);
            marine.SetIdentity(displayName, s_tints[_members.Count % s_tints.Length], sprite);
            int lookIndex = _looks != null && sprite != null ? System.Array.IndexOf(_looks, sprite) : -1;
            if (_muzzles != null && lookIndex >= 0 && lookIndex < _muzzles.Length)
            {
                marine.Weapon.SetMuzzle(_muzzles[lookIndex]);
            }
            marine.SetRollFrames(FramesFor(sprite, _rollFrames, _rollFrameCount));
            marine.SetDeathFrames(FramesFor(sprite, _deathFrames, _deathFrameCount));
            if (maxHealth > 0f)
            {
                marine.Health.ResetHealth(maxHealth);
            }
            marine.Health.SetCurrent(health);
            marine.GetComponent<MarineAI>().SetPost(post);
            _members.Add(marine);
            return marine;
        }

        /// <summary>One look's frames out of a flattened per-look list (roll, death), or null.</summary>
        Sprite[] FramesFor(Sprite look, Sprite[] all, int count)
        {
            int index = _looks != null && look != null ? System.Array.IndexOf(_looks, look) : -1;
            if (index < 0 || count <= 0 || all == null || (index + 1) * count > all.Length)
            {
                return null;
            }
            var frames = new Sprite[count];
            System.Array.Copy(all, index * count, frames, 0, count);
            return System.Array.TrueForAll(frames, f => f != null) ? frames : null;
        }

        /// <summary>The marine's own look, from a stable hash of their name, skipping looks already on shift.</summary>
        Sprite LookFor(string displayName)
        {
            if (_looks == null || _looks.Length == 0)
            {
                return null;
            }
            uint hash = 2166136261;
            foreach (char c in displayName)
            {
                hash = (hash ^ c) * 16777619;
            }
            int start = (int)(hash % (uint)_looks.Length);
            for (int i = 0; i < _looks.Length; i++)
            {
                var look = _looks[(start + i) % _looks.Length];
                if (!_members.Exists(m => m.Sprite == look))
                {
                    return look;
                }
            }
            return _looks[start];
        }

        /// <summary>You took control of a marine (and whether they were calling for help), for the radio voices.</summary>
        public static event System.Action<Marine, bool> TookControl;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetTookControl() => TookControl = null;

        readonly List<PlayerMarineInput> _players = new();

        /// <summary>The human players: player 1 always, player 2 in local co-op.</summary>
        public IReadOnlyList<PlayerMarineInput> Players
        {
            get
            {
                if (_players.Count == 0 && _player != null)
                {
                    _players.Add(_player);
                }
                return _players;
            }
        }

        /// <summary>Adds player 2 (local co-op); they take a free marine as soon as there is one.</summary>
        public void AddPlayer(PlayerMarineInput player)
        {
            _ = Players;   // player 1 first
            if (!_players.Contains(player))
            {
                _players.Add(player);
            }
        }

        /// <summary>Player 2 leaves: their marine goes back to its AI order.</summary>
        public void RemovePlayer(PlayerMarineInput player)
        {
            if (player == _player || !_players.Remove(player))
            {
                return;
            }
            Release(player);
        }

        void Release(PlayerMarineInput player)
        {
            var marine = player.Marine;
            if (marine != null)
            {
                marine.SetControlled(false);
                marine.Weapon.ReloadTimeScale = 1f;
            }
            player.SetMarine(null);
        }

        /// <summary>Player 1 takes control of a marine.</summary>
        public void TakeControl(Marine marine) => TakeControl(_player, marine);

        /// <summary>
        /// Every other player (local co-op) takes a free marine now, before the night starts (otherwise they take one
        /// once marines can act), so the split screen and the night tour have both players' marines from the start.
        /// </summary>
        public void SeatOtherPlayers()
        {
            foreach (var player in Players)
            {
                if (player != _player && (player.Marine == null || player.Marine.Health.IsDead))
                {
                    TakeControl(player, NextAlive(player, +1));
                }
            }
        }

        public void TakeControl(PlayerMarineInput player, Marine marine)
        {
            // Another player's marine can't be taken.
            if (player == null || marine == null || marine == player.Marine || (marine.IsControlled && marine.ControlledBy != player.Index))
            {
                return;
            }
            bool wasCalling = player.Marine != null && IsCallingForHelp(marine);
            Release(player);
            player.SetMarine(marine);
            marine.SetControlled(true, player.Index);
            marine.Weapon.ReloadTimeScale = Fatigue.ReloadTimeScale;
            TookControl?.Invoke(marine, wasCalling);
        }

        public bool IsCallingForHelp(Marine marine) => !marine.IsControlled && marine.GetComponent<MarineAI>().IsCallingForHelp;

        void Update()
        {
            var night = NightController.Instance;
            if (_members.Count == 0 || night == null || !night.MarinesCanAct)
            {
                return;
            }
            HealFromMedics();
            foreach (var player in Players)
            {
                UpdatePlayer(player);
            }
        }

        /// <summary>
        /// Dev only (balance simulations): nobody is controlled, so the whole squad runs on its AI, the player's
        /// marine included.
        /// </summary>
        public static bool DevAutoPlay { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDevAutoPlay() => DevAutoPlay = false;

        void UpdatePlayer(PlayerMarineInput player)
        {
            if (DevAutoPlay)
            {
                Release(player);
                return;
            }
            if (player.Marine == null || player.Marine.Health.IsDead)
            {
                TakeControl(player, NextAlive(player, +1));
                return;
            }
            // 1-3 and LB / RB belong to the order menu while its opener has it open.
            var input = player.Input;
            if (input == null || UI.OrderMenu.OpenedBy == input)
            {
                return;
            }
            if (input.SwitchNextPressed)
            {
                TakeControl(player, FirstCallingForHelp() ?? NextAlive(player, +1));
            }
            else if (input.SwitchPreviousPressed)
            {
                TakeControl(player, NextAlive(player, -1));
            }
            else
            {
                int slot = input.SelectedMarineSlot;
                if (slot >= 0 && slot < _members.Count && !_members[slot].Health.IsDead)
                {
                    TakeControl(player, _members[slot]);
                }
            }
        }

        /// <summary>Medics heal the other living marines near them.</summary>
        void HealFromMedics()
        {
            foreach (var medic in _members)
            {
                var trait = medic.Strength;
                if (trait == null || trait.medicHealPerSecond <= 0f || medic.Health.IsDead)
                {
                    continue;
                }
                foreach (var other in _members)
                {
                    if (other != medic && !other.Health.IsDead && other.Health.Current < other.Health.Max
                        && (other.Position - medic.Position).sqrMagnitude <= trait.medicRadius * trait.medicRadius)
                    {
                        other.Health.SetCurrent(other.Health.Current + trait.medicHealPerSecond * Time.deltaTime);
                    }
                }
            }
        }

        Marine FirstCallingForHelp()
        {
            foreach (var marine in _members)
            {
                if (!marine.Health.IsDead && IsCallingForHelp(marine))
                {
                    return marine;
                }
            }
            return null;
        }

        /// <summary>
        /// The next living marine after this player's, in squad order (step -1 goes backwards), skipping marines the
        /// other player controls.
        /// </summary>
        Marine NextAlive(PlayerMarineInput player, int step)
        {
            int start = Mathf.Max(0, _members.IndexOf(player.Marine));
            for (int i = 1; i <= _members.Count; i++)
            {
                var marine = _members[((start + i * step) % _members.Count + _members.Count) % _members.Count];
                if (!marine.Health.IsDead && marine != player.Marine && !marine.IsControlled)
                {
                    return marine;
                }
            }
            return null;
        }
    }
}
