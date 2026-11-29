using UnityEngine;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// Optional aiming aids for the controlled marine: a crosshair at the aim point and a laser sight from the muzzle
    /// to whatever the shot would hit. Cycled with T / the gamepad View button or in Settings, and remembered between
    /// sessions. It stays a player setting, not part of the difficulty (decided 2026-11-09).
    /// </summary>
    [DefaultExecutionOrder(200)]   // after CameraFollow and SplitScreen, so the crosshair snaps to where the camera is now
    public class AimHelper : MonoBehaviour
    {
        public enum Mode { Off, Crosshair, Laser, Both }

        const string PrefKey = "AimHelperMode";
        /// <summary>Player 2's own mode in local co-op (player 1's is <see cref="PrefKey"/>, the one Settings shows).</summary>
        const string Player2PrefKey = "AimHelperMode.P2";
        /// <summary>
        /// The toggle acts on a short press, let go: on a pad it's Back, which player 2 also holds to leave, so a hold
        /// doesn't change the mode on the way out.
        /// </summary>
        const float TapSeconds = 0.4f;

        [SerializeField] GameInput _input;
        [SerializeField] PlayerMarineInput _player;
        [SerializeField] SpriteRenderer _crosshair;
        [SerializeField] LineRenderer _laser;
        [Tooltip("With a gamepad, how far ahead of the marine the crosshair sits when nothing is in the way.")]
        [SerializeField] float _stickCrosshairDistance = 6f;

        public static AimHelper Instance { get; private set; }
        /// <summary>Player 2's aim helper in local co-op, or null.</summary>
        public static AimHelper Player2 { get; private set; }

        string _prefKey = PrefKey;
        float _toggleDownAt = float.NegativeInfinity;

        /// <summary>The saved mode, also outside a night (for the settings screen).</summary>
        public static Mode StoredMode => (Mode)PlayerPrefs.GetInt(PrefKey, (int)Mode.Crosshair);

        /// <summary>Steps the saved mode (and tonight's, if a night is running).</summary>
        public static void StepStoredMode(int direction)
        {
            var mode = (Mode)(((int)StoredMode + direction + 4) % 4);
            PlayerPrefs.SetInt(PrefKey, (int)mode);
            if (Instance != null)
            {
                Instance.Current = mode;
                Instance.ChangedAt = Time.unscaledTime;
            }
        }

        public static string ModeName(Mode mode) => mode switch
        {
            Mode.Off => "Off",
            Mode.Crosshair => "Crosshair",
            Mode.Laser => "Laser",
            _ => "Crosshair + laser",
        };

        public Mode Current { get; private set; }

        // ---------- Local co-op: each player's colour ----------

        /// <summary>
        /// Each player's colour in local co-op, on their crosshair, laser and the ground ring under their marine, so two
        /// players close together in a crowd can tell their marines apart (tuned on the Co-op Player Colours page,
        /// 2026-11-20). Single player keeps the white crosshair and has player 1's red laser, without the ring.
        /// </summary>
        public static readonly Color Player1Colour = new Color32(0xe8, 0x45, 0x3c, 0xff);
        public static readonly Color Player2Colour = new Color32(0x3f, 0x8f, 0xe8, 0xff);
        /// <summary>The ring: a soft disc with a 2-pixel ring at its edge, 12 art pixels across the radius, at 20%.</summary>
        const int RingRadius = 12, RingWidth = 2;
        const float RingAlpha = 0.2f, LaserAlpha = 0.3f;
        const int RingSortingOrder = 9;   // just under the marines (10)

        Color _laserStart, _laserEnd;
        bool _laserColoursKept;
        SpriteRenderer _ring;
        static Sprite s_ringSprite;

        public static Color ColourOf(int player) => player == 0 ? Player1Colour : Player2Colour;
        /// <summary>Unscaled time of the last change, so the HUD can announce it briefly.</summary>
        public float ChangedAt { get; private set; } = float.NegativeInfinity;

        bool ShowsCrosshair => Current == Mode.Crosshair || Current == Mode.Both;
        bool ShowsLaser => Current == Mode.Laser || Current == Mode.Both;

        /// <summary>Points a copy of player 1's aim helper at another player (local co-op).</summary>
        public void SetPlayer(PlayerMarineInput player, GameInput input)
        {
            _player = player;
            _input = input;
            // Player 2 keeps a mode of their own.
            Player2 = this;
            _prefKey = Player2PrefKey;
            Current = (Mode)PlayerPrefs.GetInt(Player2PrefKey, (int)StoredMode);
        }

        void Awake()
        {
            // Player 1's is the one the settings and the HUD talk to.
            if (Instance == null)
            {
                Instance = this;
            }
            Current = (Mode)PlayerPrefs.GetInt(PrefKey, (int)Mode.Crosshair);
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            if (Player2 == this)
            {
                Player2 = null;
            }
            if (_input != null && _input.UsesMouse)
            {
                CursorVisibility.CrosshairCovers = false;
            }
        }

        void Update()
        {
            if (_input.ToggleAimHelperPressed)
            {
                _toggleDownAt = Time.unscaledTime;
            }
            if (_input.ToggleAimHelperReleased && Time.unscaledTime - _toggleDownAt <= TapSeconds)
            {
                _toggleDownAt = float.NegativeInfinity;
                Current = (Mode)(((int)Current + 1) % 4);
                PlayerPrefs.SetInt(_prefKey, (int)Current);
                ChangedAt = Time.unscaledTime;
            }
        }

        void LateUpdate()
        {
            var night = NightController.Instance;
            var marine = _player.Marine;
            bool active = marine != null && !marine.Health.IsDead && (night == null || night.MarinesCanAct);
            bool pointer = _input.LastAimDevice == GameInput.AimDevice.Pointer;

            // Our crosshair replaces the system cursor while playing with the mouse (the helper of the player who has the
            // mouse decides: player 1, or player 2 on the keyboard and mouse). CursorVisibility also hides it while a
            // pad is in use.
            if (_input.UsesMouse)
            {
                CursorVisibility.CrosshairCovers = active && pointer && ShowsCrosshair;
            }

            bool coop = CoopPlayers.IsCoop;
            UpdateRing(coop, marine);
            Colour(coop);

            if (!active || Current == Mode.Off)
            {
                _crosshair.enabled = false;
                _laser.enabled = false;
                return;
            }

            Vector2 origin = marine.Weapon.MuzzlePosition;
            Vector2 direction = marine.AimDirection;
            float range = marine.Weapon.Data.range;
            // The laser ends where a shot would stop (turrets let shots pass, so it goes past them too).
            // In fog the laser fades out where the haze closes in.
            float length = World.NightConditions.FogSight > 0f ? Mathf.Min(range, World.NightConditions.FogSight) : range;
            foreach (var hit in Physics2D.RaycastAll(origin, direction, range, GameLayers.ProjectileHitMask))
            {
                if (GameLayers.StopsProjectiles(hit.collider))
                {
                    length = Mathf.Min(length, hit.distance);
                    break;
                }
            }

            _laser.enabled = ShowsLaser;
            if (ShowsLaser)
            {
                _laser.SetPosition(0, origin);
                _laser.SetPosition(1, origin + direction * length);
            }

            _crosshair.enabled = ShowsCrosshair;
            if (ShowsCrosshair)
            {
                Vector2 at = pointer ? _player.AimPoint : origin + direction * Mathf.Min(length, _stickCrosshairDistance);
                _crosshair.transform.position = SnapToPixels(at);
            }
        }

        /// <summary>
        /// Puts the crosshair's texels exactly on the night picture's art pixels. Left where the mouse puts it, a texel
        /// edge often lands right on a pixel centre (the mouse moves in screen pixels, 2 to 3 per art pixel), and then
        /// the low-resolution picture picks texels unevenly: the ticks slip a pixel and the centre dot drops out.
        /// </summary>
        Vector2 SnapToPixels(Vector2 position)
        {
            var camera = _player.ViewCamera;
            var sprite = _crosshair.sprite;
            if (camera == null || sprite == null || World.SplitScreen.Active)
            {
                return position;
            }
            float ppu = sprite.pixelsPerUnit;
            Vector2 corner = camera.ViewportToWorldPoint(Vector3.zero);
            Vector2 pivot = sprite.pivot;
            Vector2 fraction = new(pivot.x - Mathf.Floor(pivot.x), pivot.y - Mathf.Floor(pivot.y));
            Vector2 pixels = (position - corner) * ppu - fraction;
            return corner + (new Vector2(Mathf.Round(pixels.x), Mathf.Round(pixels.y)) + fraction) / ppu;
        }

        /// <summary>The laser in the player's colour (player 1's red in single player too); the crosshair too in co-op, white alone.</summary>
        void Colour(bool coop)
        {
            if (!_laserColoursKept)
            {
                _laserColoursKept = true;
                _laserStart = _laser.startColor;
                _laserEnd = _laser.endColor;
            }
            var colour = ColourOf(_player.Index);
            // The crosshair is white with a dark edge, so tinting it colours the white and keeps the edge.
            _crosshair.color = coop ? colour : Color.white;
            // Fading out along the laser as before (its end at about a third of its start).
            _laser.startColor = new Color(colour.r, colour.g, colour.b, LaserAlpha);
            _laser.endColor = new Color(colour.r, colour.g, colour.b, LaserAlpha * _laserEnd.a / Mathf.Max(0.01f, _laserStart.a));
        }

        /// <summary>The ground ring under the player's marine, in co-op only (also before the night, for the night tour).</summary>
        void UpdateRing(bool coop, Marine marine)
        {
            bool show = coop && marine != null && !marine.Health.IsDead;
            if (_ring == null)
            {
                if (!show)
                {
                    return;
                }
                _ring = new GameObject("Player Ring").AddComponent<SpriteRenderer>();
                _ring.transform.SetParent(transform, false);
                _ring.sprite = RingSprite();
                // Unlit, like the crosshair, so it shows in the dark.
                _ring.sharedMaterial = _crosshair.sharedMaterial;
                _ring.sortingLayerID = _crosshair.sortingLayerID;
                _ring.sortingOrder = RingSortingOrder;
            }
            _ring.enabled = show;
            if (show)
            {
                _ring.color = ColourOf(_player.Index);
                // The drawn (interpolated) position, on the pixel grid.
                Vector2 at = marine.transform.position;
                _ring.transform.position = new Vector3(Mathf.Round(at.x * 16f) / 16f, Mathf.Round(at.y * 16f) / 16f, 0f);
            }
        }

        /// <summary>A white soft disc with a ring at its edge (tinted per player): the alpha fades from 9% at the middle
        /// to nothing at the edge, and the ring is RingWidth pixels at RingAlpha.</summary>
        static Sprite RingSprite()
        {
            if (s_ringSprite != null)
            {
                return s_ringSprite;
            }
            int size = RingRadius * 2 + 3;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Player Ring" };
            var pixels = new Color32[size * size];
            float c = (size - 1) / 2f, outer = RingRadius + 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float alpha = 0f;
                    if (d <= outer)
                    {
                        float t = d / outer;
                        alpha = RingAlpha * 0.45f * (1f - t * t);
                        if (d > outer - RingWidth)
                        {
                            alpha = RingAlpha;
                        }
                    }
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            s_ringSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
            return s_ringSprite;
        }
    }
}
