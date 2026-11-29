using GraveyardShift.Combat;
using GraveyardShift.Marines;
using GraveyardShift.World;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Night HUD: the squad list, ammo, the intro and pause messages, and arrows at the screen edge
    /// pointing to off-screen marines who are calling for help.
    /// </summary>
    public class NightHud : MonoBehaviour
    {
        [SerializeField] PlayerMarineInput _player;
        [SerializeField] Squad _squad;
        [SerializeField] Camera _camera;
        [SerializeField] Text _message;
        [SerializeField] Text _hint;
        [SerializeField] Text _toast;
        [Tooltip("One arrow per squad slot, each with a Text child for the slot number.")]
        [SerializeField] RectTransform[] _helpArrows;
        [Tooltip("Points at a Grabber carrying a colonist off the screen.")]
        [SerializeField] RectTransform _abductArrow;
        [Tooltip("Darkens the screen edges with fatigue.")]
        [SerializeField] Image _vignette;
        [SerializeField] NightWeather _weather;
        [Tooltip("One card per squad slot.")]
        [SerializeField] SquadCard[] _cards;
        [SerializeField] WeaponPanel _weaponPanel;

        // The parts of the HUD the night's tour points at (GuidedTour), in single player.
        public Camera TourCamera => _camera;
        public Marines.Marine TourMarine => _player != null ? _player.Marine : null;
        public RectTransform[] TourCards => _cards != null ? System.Array.ConvertAll(_cards, c => (RectTransform)c.transform) : new RectTransform[0];
        public RectTransform TourColony => _message != null ? _message.transform.parent.GetComponentInChildren<ColonyStatusPanel>(true)?.transform as RectTransform : null;
        public RectTransform TourWeapon => _weaponPanel != null ? (RectTransform)_weaponPanel.transform : null;
        public RectTransform TourToast => _toast != null ? _toast.rectTransform : null;

        // The same for split-screen co-op: each player's marine, squad card and weapon panel.
        public Marines.Marine TourMarineOf(int player) => _squad != null && player < _squad.Players.Count ? _squad.Players[player].Marine : null;
        public RectTransform TourCardOf(Marines.Marine marine)
        {
            int slot = marine != null && _squad != null && _cards != null ? IndexOf(_squad.Members, marine) : -1;
            return slot >= 0 && slot < _cards.Length ? (RectTransform)_cards[slot].transform : null;
        }
        public RectTransform TourWeaponOf(int player) => player == 0 ? TourWeapon : _weaponPanel2 != null ? (RectTransform)_weaponPanel2.transform : null;

        static int IndexOf(System.Collections.Generic.IReadOnlyList<Marines.Marine> list, Marines.Marine marine)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == marine)
                {
                    return i;
                }
            }
            return -1;
        }

        void LateUpdate()
        {
            var night = NightController.Instance;
            if (night == null)
            {
                return;
            }

            // The night, clock, shelter and generator are on the ColonyStatusPanel.
            UpdateSquad();
            float pulse = 0.08f * Mathf.Sin(Time.time * 1.6f);
            _vignette.color = new Color(0f, 0f, 0f, Mathf.Clamp01(Fatigue.Level * 0.8f + (Fatigue.Level > 0.5f ? pulse : 0f)));

            // In local co-op without the split (one player has no marine left), the panel shows the other player's.
            var marine = _player.Marine;
            if (marine == null || marine.Health.IsDead)
            {
                foreach (var other in _squad.Players)
                {
                    if (other.Marine != null && !other.Marine.Health.IsDead)
                    {
                        marine = other.Marine;
                        break;
                    }
                }
            }
            _weaponPanel.Show(marine);
            CheckLowAmmo();
            UpdateHurtFlash();
            UpdateCoop(night);

            UpdateTaskArrow();
            FitToast();
            if (_abductArrow != null)
            {
                // A Grabber carrying someone off comes first; otherwise a Crawler digging a burrow.
                var other = Time.time < _digUntil ? _digAt : Time.time - _breachAt < 8f ? _breachPoint : (Vector2?)null;
                var target = NearestCarrier(_player.Marine) ?? other;
                if (World.SplitScreen.Active)
                {
                    // Each half points to the Grabber nearest its own player.
                    PlaceSplitArrows(_abductArrow, ref _abductArrow2, target, NearestCarrier(PlayerMarine(1)) ?? other);
                }
                else
                {
                    PlaceArrow(_abductArrow, target);
                    HideCopy(_abductArrow2);
                }
            }

            // The aim helper changed last (either player's in co-op).
            var aimHelper = AimHelper.Instance;
            var aimHelper2 = AimHelper.Player2;
            if (aimHelper2 != null && (aimHelper == null || aimHelper2.ChangedAt > aimHelper.ChangedAt))
            {
                aimHelper = aimHelper2;
            }
            var plan = GraveyardShift.Aliens.NightPlan.Current;
            bool stick = night.Input != null && night.Input.LastAimDevice == GameInput.AimDevice.Stick;
            bool coop = _squad.Players.Count > 1;
            _toast.text = Time.time - _breachAt < 4f
                ? $"THE FENCE IS DOWN: {_breachName.ToUpperInvariant()}"
                : Time.time - _helpCallAt < 3.5f && _helpCaller != null && !_helpCaller.Health.IsDead && _squad.IsCallingForHelp(_helpCaller)
                ? $"{_helpCaller.DisplayName.ToUpperInvariant()} NEEDS HELP! " + (coop
                    ? $"SWITCH: {EachPlayer(SwitchKeys)}"
                    : stick ? $"{SwitchKeys(night.Input)} TO SWITCH" : $"{SwitchKeys(night.Input)} TO SWITCH TO THEM")
                : Time.time - _ordersHintAt < 5f
                ? (coop ? $"SQUAD ORDERS: {EachPlayer(input => input.Prompt("Orders"))}"
                    : stick ? $"{night.Input.Prompt("Orders")}: GIVE THE SQUAD ORDERS" : $"PRESS {night.Input.Prompt("Orders")} TO GIVE THE SQUAD ORDERS")
                : Time.time - _lowAmmoAt < 3f
                ? "LOW AMMO: THE SUPPLY IS RUNNING OUT"
                : Time.time - _grabbedAt < 3f
                ? "COLONIST TAKEN! STOP THE GRABBER"
                : Time.time - _burrowEventAt < 3f
                ? _burrowText
                : aimHelper != null && Time.unscaledTime - aimHelper.ChangedAt < 2f
                ? (coop ? (aimHelper == AimHelper.Player2 ? "P2 " : "P1 ") : "") + $"AIM HELPER: {aimHelper.Current.ToString().ToUpperInvariant()}"
                : night.DawnReached && night.IsCombatActive
                ? DawnLeftText()
                : plan != null && night.IsCombatActive && !World.NightConditions.Rainy && plan.WaveJustStarted(night.Progress, 0.02f)
                    ? "MOVEMENT ON THE PERIMETER"
                    : "";

            switch (night.Current)
            {
                case NightController.State.Intro:
                    string weather = _weather.Current != NightWeather.Kind.Clear ? $"Tonight: {NightWeather.Describe(_weather.Current)}.  " : "";
                    Show($"NIGHT SHIFT {night.NightNumber}", $"{weather}Hold the colony until dawn ({night.DawnText}).");
                    break;
                case NightController.State.Playing when plan != null && plan.HordeJustStarted(night.Progress, 0.035f):
                    Show("HOLD UNTIL DAWN", "The horde is coming over the fence.");
                    break;
                default:
                    Show("", "");
                    break;
            }
        }

        /// <summary>The keys that switch marines on the device this player uses: "LB / RB" on a pad, "SHIFT" on the keyboard.</summary>
        static string SwitchKeys(GameInput input) => input == null ? ""
            : input.LastAimDevice == GameInput.AimDevice.Stick
                ? $"{input.Prompt("SwitchPrevious")} / {input.Prompt("SwitchNext")}"
                : input.Prompt("SwitchNext");

        /// <summary>Local co-op: each player's own keys, "P1 LB / RB, P2 SHIFT".</summary>
        string EachPlayer(System.Func<GameInput, string> keys)
        {
            var parts = new System.Collections.Generic.List<string>();
            foreach (var player in _squad.Players)
            {
                if (player.Input != null)
                {
                    parts.Add($"P{player.Index + 1} {keys(player.Input)}");
                }
            }
            return string.Join(", ", parts);
        }

        void UpdateSquad()
        {
            bool blink = Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.35f;
            var members = _squad.Members;
            for (int i = 0; i < _helpArrows.Length; i++)
            {
                bool calling = i < members.Count && !members[i].Health.IsDead && _squad.IsCallingForHelp(members[i]);
                Vector2? at = calling ? members[i].Position : null;
                // A marine calling for help is marked even on screen: an arrow bobbing over their head.
                _helpArrows2 ??= new RectTransform[_helpArrows.Length];
                PlaceArrows(_helpArrows[i], ref _helpArrows2[i], at, markOnScreen: true);
                UpdateTalkArrow(i, i < members.Count && at == null ? members[i] : null);
            }
            for (int i = 0; i < _cards.Length; i++)
            {
                var m = i < members.Count ? members[i] : null;
                bool calling = m != null && !m.Health.IsDead && _squad.IsCallingForHelp(m);
                _cards[i].Show(m, i + 1, m != null && m.IsControlled, calling, blink);
            }
        }

        /// <summary>Puts the arrow at the screen edge in the marine's direction, or hides it when on screen.</summary>
        void PlaceArrow(RectTransform arrow, Marine marine) => PlaceArrow(arrow, marine != null ? marine.Position : (Vector2?)null);

        RectTransform[] _helpArrows2;
        RectTransform _abductArrow2;

        /// <summary>
        /// While split: the arrow for player 1's half (from their camera, on the left) and a copy for player 2's half
        /// (from their camera, on the right), so each player sees where the trouble is from their own view.
        /// </summary>
        void PlaceSplitArrows(RectTransform arrow, ref RectTransform copy, Vector2? position, bool markOnScreen = false) =>
            PlaceSplitArrows(arrow, ref copy, position, position, markOnScreen);

        /// <summary>The split arrows with a target of each half's own (player 1's on the left).</summary>
        void PlaceSplitArrows(RectTransform arrow, ref RectTransform copy, Vector2? left, Vector2? right, bool markOnScreen = false)
        {
            if (copy == null)
            {
                copy = Instantiate(arrow, arrow.parent);
                copy.name = arrow.name + " (P2)";
            }
            PlaceArrow(arrow, left, _camera, new Rect(0f, 0f, 0.5f, 1f), markOnScreen);
            PlaceArrow(copy, right, World.SplitScreen.Player2Camera, new Rect(0.5f, 0f, 0.5f, 1f), markOnScreen);
        }

        /// <summary>
        /// An arrow toward something (or bobbing over it when it's in view, with <paramref name="markOnScreen"/>):
        /// once over the whole picture in single player, once per half while split.
        /// </summary>
        void PlaceArrows(RectTransform arrow, ref RectTransform copy, Vector2? position, bool markOnScreen)
        {
            if (World.SplitScreen.Active)
            {
                PlaceSplitArrows(arrow, ref copy, position, markOnScreen);
            }
            else
            {
                PlaceArrow(arrow, position, _camera, new Rect(0f, 0f, 1f, 1f), markOnScreen);
                HideCopy(copy);
            }
        }

        static void HideCopy(RectTransform copy)
        {
            if (copy != null)
            {
                copy.gameObject.SetActive(false);
            }
        }

        void PlaceArrow(RectTransform arrow, Vector2? position) => PlaceArrow(arrow, position, _camera, new Rect(0f, 0f, 1f, 1f));

        /// <summary>
        /// An arrow at the edge of a view pointing at something off it (hidden when it's in view). The area is the
        /// part of the HUD frame the view covers: all of it, or one half while split.
        /// </summary>
        void PlaceArrow(RectTransform arrow, Vector2? position, Camera camera, Rect area, bool markOnScreen = false)
        {
            if (position == null || camera == null)
            {
                arrow.gameObject.SetActive(false);
                return;
            }
            Vector2 viewport = camera.WorldToViewportPoint(position.Value);
            bool onScreen = viewport.x > 0.04f && viewport.x < 0.96f && viewport.y > 0.06f && viewport.y < 0.94f;
            arrow.gameObject.SetActive(!onScreen || markOnScreen);
            if (onScreen)
            {
                if (markOnScreen)
                {
                    // Over their head, pointing down at them, bobbing.
                    float bob = 1.7f + 0.25f * Mathf.Sin(Time.unscaledTime * 8f);
                    Vector2 above = camera.WorldToViewportPoint(position.Value + new Vector2(0f, bob));
                    arrow.anchorMin = arrow.anchorMax = area.min + Vector2.Scale(above, area.size);
                    arrow.anchoredPosition = Vector2.zero;
                    arrow.localRotation = Quaternion.Euler(0f, 0f, -90f);
                    arrow.GetChild(0).rotation = Quaternion.identity;
                }
                return;
            }
            Vector2 direction = viewport - new Vector2(0.5f, 0.5f);
            float scale = 0.44f / Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.y));
            Vector2 edge = new Vector2(0.5f, 0.5f) + direction * scale;
            edge = area.min + Vector2.Scale(edge, area.size);
            arrow.anchorMin = arrow.anchorMax = edge;
            arrow.anchoredPosition = Vector2.zero;
            // Angle from the world direction, so it's right in a half-width view too.
            Vector2 world = position.Value - (Vector2)camera.transform.position;
            arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(world.y, world.x) * Mathf.Rad2Deg);
            arrow.GetChild(0).rotation = Quaternion.identity;
        }

        float _grabbedAt = float.NegativeInfinity;
        float _breachAt = float.NegativeInfinity;
        Vector2 _breachPoint;
        string _breachName = "";

        void OnBreach(int section)
        {
            var breaches = World.FenceBreaches.Instance;
            if (breaches == null)
            {
                return;
            }
            _breachAt = Time.time;
            _breachPoint = breaches.CentreOf(section);
            _breachName = breaches.NameOf(section);
        }
        float _ordersHintAt = float.NegativeInfinity;
        const string OrdersHintKey = "GraveyardShift.Hint.Orders";

        /// <summary>The first help call ever (with tutorial hints on) points at the order menu, once.</summary>
        float _helpCallAt = float.NegativeInfinity;
        Marine _helpCaller;

        void OnCalledForHelp(Marines.Marine marine, string post)
        {
            // Shown on the toast line for a few seconds (the fence going down still comes first).
            _helpCallAt = Time.time;
            _helpCaller = marine;
            if (GameSettings.TutorialHints && PlayerPrefs.GetInt(OrdersHintKey, 0) == 0)
            {
                PlayerPrefs.SetInt(OrdersHintKey, 1);
                PlayerPrefs.Save();
                _ordersHintAt = Time.time + 3.5f;   // after the help call itself
            }
        }

        float _burrowEventAt = float.NegativeInfinity, _digUntil;
        Vector2 _digAt;
        string _burrowText = "";

        void OnEnable()
        {
            Aliens.Alien.Grabbed += OnGrabbed;
            World.FenceBreaches.Opened += OnBreach;
            Marines.MarineAI.CalledForHelp += OnCalledForHelp;
            Aliens.BurrowManager.DigStarted += OnDigStarted;
            Aliens.BurrowManager.Opened += OnBurrowOpened;
            Aliens.BurrowManager.Collapsed += OnBurrowCollapsed;
            World.SideTasks.Announced += BurrowToast;
        }

        void OnDisable()
        {
            Aliens.Alien.Grabbed -= OnGrabbed;
            World.FenceBreaches.Opened -= OnBreach;
            Marines.MarineAI.CalledForHelp -= OnCalledForHelp;
            Aliens.BurrowManager.DigStarted -= OnDigStarted;
            Aliens.BurrowManager.Opened -= OnBurrowOpened;
            Aliens.BurrowManager.Collapsed -= OnBurrowCollapsed;
            World.SideTasks.Announced -= BurrowToast;
        }

        /// <summary>How long the amber arrow marks a marine who just spoke on the radio.</summary>
        const float TalkMarkSeconds = 2.5f;
        static readonly Color32 TalkColour = new(242, 163, 58, 255), TalkOutline = new(48, 28, 6, 255);
        RectTransform[] _talkArrows, _talkArrows2;
        Sprite _talkSprite;

        /// <summary>
        /// The arrow sprite is drawn red, and a tint only multiplies it, so the amber arrow is a recoloured copy: the
        /// red fill becomes amber and the dark outline dark brown. Made once, through a render texture, so the source
        /// needn't be readable.
        /// </summary>
        static Sprite Recolour(Sprite source, Color32 fill, Color32 outline)
        {
            var rect = source.textureRect;
            var rt = RenderTexture.GetTemporary(source.texture.width, source.texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source.texture, rt);
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var copy = new Texture2D((int)rect.width, (int)rect.height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            copy.ReadPixels(new Rect(rect.x, rect.y, rect.width, rect.height), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            var pixels = copy.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                if (p.a > 0)
                {
                    var c = p.r > 128 ? fill : outline;
                    pixels[i] = new Color32(c.r, c.g, c.b, p.a);
                }
            }
            copy.SetPixels32(pixels);
            copy.Apply();
            return Sprite.Create(copy, new Rect(0, 0, rect.width, rect.height), source.pivot / rect.size, source.pixelsPerUnit);
        }

        /// <summary>
        /// A marine who starts a line on the radio is marked for a few seconds, so you know where the voice comes from:
        /// an amber copy of their help arrow (with their slot number) over their head, or at the edge toward them.
        /// Not for the marine a player controls, nor while the help arrow marks them.
        /// </summary>
        void UpdateTalkArrow(int slot, Marine marine)
        {
            _talkArrows ??= new RectTransform[_helpArrows.Length];
            bool talking = marine != null && !marine.Health.IsDead && !marine.IsControlled
                && Sound.Radio.SpokeRecently(marine.DisplayName, TalkMarkSeconds);
            if (_talkArrows[slot] == null)
            {
                if (!talking)
                {
                    return;
                }
                _talkArrows[slot] = Instantiate(_helpArrows[slot], _helpArrows[slot].parent);
                _talkArrows[slot].name = $"Talk Arrow {slot + 1}";
                var image = _talkArrows[slot].GetComponent<Image>();
                if (image != null && image.sprite != null)
                {
                    _talkSprite ??= Recolour(image.sprite, TalkColour, TalkOutline);
                    image.sprite = _talkSprite;
                    image.color = Color.white;
                }
            }
            Vector2? at = talking ? marine.Position : null;
            _talkArrows2 ??= new RectTransform[_helpArrows.Length];
            PlaceArrows(_talkArrows[slot], ref _talkArrows2[slot], at, markOnScreen: true);
        }

        RectTransform _taskArrow, _taskArrow2;
        TaskPanel _taskPanel;

        /// <summary>
        /// The side task's arrow (a green recoloured copy of the Grabber arrow): at the screen's edge toward the task, or bobbing
        /// over it when it's in view; and the task's progress line in the toast.
        /// </summary>
        void UpdateTaskArrow()
        {
            var tasks = World.SideTasks.Instance;
            if (tasks == null || _abductArrow == null)
            {
                return;
            }
            if (_taskArrow == null)
            {
                _taskArrow = Instantiate(_abductArrow, _abductArrow.parent);
                _taskArrow.name = "Task Arrow";
                // A recoloured copy of the red sprite (a tint over red came out brown).
                var image = _taskArrow.GetComponent<Image>();
                if (image != null && image.sprite != null)
                {
                    image.sprite = Recolour(image.sprite, new Color32(115, 242, 128, 255), new Color32(12, 42, 18, 255));
                    image.color = Color.white;
                }
            }
            // Each player sees it from their own half while split (the copy is made from the green arrow).
            PlaceArrows(_taskArrow, ref _taskArrow2, tasks.Target, markOnScreen: true);
            if (_taskPanel == null)
            {
                // On the colony status panel's plate, in the HUD's frame (the same one as the join hint).
                var status = _message.transform.parent.GetComponentInChildren<ColonyStatusPanel>(true);
                var plate = status != null ? status.GetComponent<Image>() : null;
                var drawUnder = new System.Collections.Generic.List<Transform> { _abductArrow, _taskArrow };
                if (_helpArrows != null)
                {
                    foreach (var arrow in _helpArrows)
                    {
                        drawUnder.Add(arrow);
                    }
                }
                _taskPanel = TaskPanel.Create((RectTransform)_message.transform.parent, plate != null ? plate.sprite : null, drawUnder.ToArray());
            }
            _taskPanel.SetCentred(World.SplitScreen.Active);
            _taskPanel.Refresh(tasks);
        }

        /// <summary>The toast wraps in the top-centre band (two lines at most), clear of the side task panel.</summary>
        void FitToast()
        {
            var frame = _toast.rectTransform.parent as RectTransform;
            if (frame == null)
            {
                return;
            }
            var size = new Vector2(TopCentre.BandWidth(frame.rect.width), TopCentre.ToastLines * _toast.fontSize * _toast.lineSpacing);
            // While split the task panel is at the top centre, so the toast and the subtitle move down under it.
            float panel = World.SplitScreen.Active && _taskPanel != null ? _taskPanel.ShownHeight : 0f;
            float top = panel > 0f ? TopCentre.PanelMargin + panel + TopCentre.Gap * 0.5f : TopCentre.ToastTop;
            var position = new Vector2(0f, -top);
            if (_toast.horizontalOverflow != HorizontalWrapMode.Wrap || _toast.rectTransform.sizeDelta != size || _toast.rectTransform.anchoredPosition != position)
            {
                _toast.horizontalOverflow = HorizontalWrapMode.Wrap;
                _toast.verticalOverflow = VerticalWrapMode.Overflow;
                var r = _toast.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 1f);
                r.anchoredPosition = position;
                r.sizeDelta = size;
            }
            // The subtitle sits under the toast's two lines (Radio reads this).
            Sound.Radio.NightSubtitleTop = TopCentre.SubtitleTop(_toast.fontSize, _toast.lineSpacing) + top - TopCentre.ToastTop;
        }

        void BurrowToast(string text)
        {
            _burrowText = text;
            _burrowEventAt = Time.time;
        }

        void OnDigStarted(Vector2 at)
        {
            _digAt = at;
            _digUntil = Time.time + (Aliens.BurrowManager.Instance != null ? Aliens.BurrowManager.Instance.DigSeconds : 6f);
            BurrowToast("A CRAWLER IS DIGGING IN! KILL IT");
        }

        void OnBurrowOpened(Vector2 at)
        {
            _digUntil = 0f;
            BurrowToast("NEW BURROW! THEY CAN COME UP THERE NOW");
        }

        void OnBurrowCollapsed(Vector2 at) => BurrowToast("BURROW COLLAPSED");

        void OnGrabbed(Aliens.Alien alien) => _grabbedAt = Time.time;

        /// <summary>The marine player <paramref name="index"/> (0 or 1) leads, or null.</summary>
        Marine PlayerMarine(int index)
        {
            foreach (var player in _squad.Players)
            {
                if (player.Index == index)
                {
                    return player.Marine;
                }
            }
            return null;
        }

        /// <summary>The Grabber carrying a colonist nearest to <paramref name="marine"/>, if any.</summary>
        Vector2? NearestCarrier(Marine marine)
        {
            var manager = Aliens.AbductionManager.Instance;
            if (manager == null || manager.Carriers.Count == 0 || marine == null)
            {
                return null;
            }
            Vector2? best = null;
            float bestDistance = float.MaxValue;
            foreach (var carrier in manager.Carriers)
            {
                if (carrier == null)
                {
                    continue;
                }
                float d = ((Vector2)carrier.transform.position - marine.Position).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = carrier.transform.position;
                }
            }
            return best;
        }

        static string DawnLeftText()
        {
            int left = GraveyardShift.Aliens.AlienSpawner.TotalAlive + GraveyardShift.Aliens.AbductionManager.CarriersAlive;
            int seconds = Mathf.CeilToInt(NightController.Instance != null ? NightController.Instance.MopUpLeft : 0f);
            return (left == 1 ? "DAWN: 1 ALIEN LEFT" : $"DAWN: {left} ALIENS LEFT") + $", BACK UNDERGROUND IN {seconds}";
        }

        HurtFlash[] _hurtFlash;

        /// <summary>Each player's red hurt flash, over their half of the screen while split.</summary>
        void UpdateHurtFlash()
        {
            _hurtFlash ??= new[] { HurtFlash.Create(_vignette.transform.parent, 0), HurtFlash.Create(_vignette.transform.parent, 1) };
            bool split = World.SplitScreen.Active;
            _hurtFlash[0].Cover(0f, split ? 0.5f : 1f);
            _hurtFlash[1].gameObject.SetActive(split);
            if (split)
            {
                _hurtFlash[1].Cover(0.5f, 1f);
            }
        }

        /// <summary>The squad's shared ammo is low below this (the same line as the low-ammo sound).</summary>
        internal static int LowAmmoAt => Sound.GameAudio.Library != null ? Sound.GameAudio.Library.lowAmmoAt : 300;

        float _lowAmmoAt = float.NegativeInfinity;
        bool _lowAmmoShown;

        /// <summary>Flashes "LOW AMMO" once when the shared supply drops below the line (again if it was refilled).</summary>
        void CheckLowAmmo()
        {
            if (NightController.Instance == null || !NightController.Instance.IsCombatActive)
            {
                return;
            }
            bool low = AmmoPool.Rounds < LowAmmoAt;
            if (low && !_lowAmmoShown)
            {
                _lowAmmoAt = Time.time;
            }
            _lowAmmoShown = low;
        }

        // ---------- Local co-op ----------

        Text _joinHint;
        bool _coopLayout;
        RectTransform _statusPanel;
        WeaponPanel _weaponPanel2;
        readonly System.Collections.Generic.Dictionary<RectTransform, Home> _home = new();

        /// <summary>Where a HUD piece sits in single player, to put it back when the split ends.</summary>
        struct Home
        {
            public Vector2 anchorMin, anchorMax, pivot, position;
            public Vector3 scale;
        }

        const float Margin = 16f, Bottom = 12f, Gap = 12f;

        /// <summary>
        /// While split, where the order menu's columns start (above the stack in the bottom centre), in the HUD frame.
        /// </summary>
        public static float SplitMenuBottom { get; private set; } = 372f;

        /// <summary>
        /// Local co-op at night: the "P2: PRESS START TO JOIN" chip (or "START OR J" with player 1 on a pad) at the top while one plays, and while the screen is
        /// split the same squad cards and weapon panel as single player, once per player: each player's card and
        /// weapon panel in the outer bottom corner of their half (player 2's mirrored), the AI marines' cards in the
        /// bottom centre and the colony status panel above them.
        /// </summary>
        void UpdateCoop(NightController night)
        {
            UpdateJoinHint(night);
            bool split = World.SplitScreen.Active && _cards != null && _cards.Length > 0 && _weaponPanel != null;
            if (split != _coopLayout)
            {
                _coopLayout = split;
                ApplyCoopLayout(split);
            }
            if (split)
            {
                var players = _squad.Players;
                var second = players.Count > 1 ? players[1].Marine : null;
                _weaponPanel2.gameObject.SetActive(second != null);
                if (second != null)
                {
                    _weaponPanel2.Show(second);
                }
                LayoutSplit();
            }
        }

        void UpdateJoinHint(NightController night)
        {
            if (_joinHint == null)
            {
                _joinHint = NewText(_message.transform.parent, "Join Hint", 20, TextAnchor.UpperCenter);
                var r = _joinHint.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 1f);
                r.anchoredPosition = new Vector2(0f, -24f);
                r.sizeDelta = new Vector2(700f, 30f);
                _joinHint.text = "P2: PRESS START TO JOIN";
                _joinHint.color = new Color(0.62f, 0.66f, 0.68f, 0.85f);
            }
            _joinHint.enabled = !Marines.CoopPlayers.IsCoop && night.Current == NightController.State.Playing;
            if (_joinHint.enabled)
            {
                _joinHint.text = Marines.CoopPlayers.JoinHint;
            }
        }

        Text NewText(Transform parent, string name, int size, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            GameFont.Apply(text, size);
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.color = Color.white;
            go.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return text;
        }

        void ApplyCoopLayout(bool split)
        {
            if (_statusPanel == null)
            {
                var panel = _cards[0].transform.parent.GetComponentInChildren<ColonyStatusPanel>(true);
                _statusPanel = panel != null ? (RectTransform)panel.transform : null;
            }
            if (split && _weaponPanel2 == null)
            {
                _weaponPanel2 = _weaponPanel.CloneFor("Weapon Panel (P2)");
            }
            var pieces = new System.Collections.Generic.List<RectTransform> { (RectTransform)_weaponPanel.transform };
            if (_statusPanel != null)
            {
                pieces.Add(_statusPanel);
            }
            foreach (var card in _cards)
            {
                pieces.Add((RectTransform)card.transform);
            }
            foreach (var r in pieces)
            {
                if (split)
                {
                    if (!_home.ContainsKey(r))
                    {
                        _home[r] = new Home { anchorMin = r.anchorMin, anchorMax = r.anchorMax, pivot = r.pivot, position = r.anchoredPosition, scale = r.localScale };
                    }
                }
                else if (_home.TryGetValue(r, out var home))
                {
                    r.anchorMin = home.anchorMin;
                    r.anchorMax = home.anchorMax;
                    r.pivot = home.pivot;
                    r.anchoredPosition = home.position;
                    r.localScale = home.scale;
                }
            }
            if (!split && _weaponPanel2 != null)
            {
                _weaponPanel2.gameObject.SetActive(false);
            }
        }

        /// <summary>Puts a HUD piece at (x, y) from the frame's bottom-left corner, at its own size.</summary>
        static void PlaceAt(RectTransform r, float x, float y)
        {
            r.anchorMin = r.anchorMax = r.pivot = Vector2.zero;
            r.anchoredPosition = new Vector2(x, y);
            r.localScale = Vector3.one;
        }

        /// <summary>
        /// The split HUD's places, every frame (who controls which marine changes): each player's own card and weapon
        /// panel in their outer corner, the AI marines' cards in the bottom centre (a row higher when they don't fit
        /// between the players' panels) and the colony status panel above them.
        /// </summary>
        void LayoutSplit()
        {
            var weapon1 = (RectTransform)_weaponPanel.transform;
            var weapon2 = (RectTransform)_weaponPanel2.transform;
            var frame = (RectTransform)weapon1.parent;
            float width = frame.rect.width;
            float cardWidth = ((RectTransform)_cards[0].transform).rect.width;
            float rowHeight = ((RectTransform)_cards[0].transform).rect.height;
            float weaponWidth = weapon1.rect.width;

            PlaceAt(weapon1, Margin + cardWidth + Gap, Bottom);
            PlaceAt(weapon2, width - Margin - cardWidth - Gap - weaponWidth, Bottom);

            var members = _squad.Members;
            int ai = 0;
            for (int i = 0; i < _cards.Length; i++)
            {
                var m = i < members.Count ? members[i] : null;
                var r = (RectTransform)_cards[i].transform;
                if (m == null)
                {
                    continue;
                }
                if (m.IsControlled)
                {
                    PlaceAt(r, m.ControlledBy == 0 ? Margin : width - Margin - cardWidth, Bottom);
                }
                else
                {
                    ai++;
                }
            }

            // The room between the two players' panels.
            float clusters = Margin + cardWidth + Gap + weaponWidth + Gap;
            float room = width - 2f * clusters;
            float y = Bottom;
            if (ai > 0)
            {
                float total = ai * cardWidth + (ai - 1) * Gap;
                if (total > room)
                {
                    y += rowHeight + Gap;
                }
                float x = (width - total) * 0.5f;
                for (int i = 0; i < _cards.Length; i++)
                {
                    var m = i < members.Count ? members[i] : null;
                    if (m != null && !m.IsControlled)
                    {
                        PlaceAt((RectTransform)_cards[i].transform, x, y);
                        x += cardWidth + Gap;
                    }
                }
                y += rowHeight + Gap;
            }
            if (_statusPanel != null)
            {
                if (y == Bottom && _statusPanel.rect.width > room)
                {
                    y += rowHeight + Gap;
                }
                PlaceAt(_statusPanel, (width - _statusPanel.rect.width) * 0.5f, y);
                y += _statusPanel.rect.height + Gap;
            }
            SplitMenuBottom = y;
        }

        void Show(string message, string hint)
        {
            _message.text = message;
            _hint.text = hint;
        }
    }
}
