using GraveyardShift.Marines;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace GraveyardShift.World
{
    /// <summary>
    /// Local co-op's split screen: while two players are in during a night, the screen is split into fixed halves,
    /// player 1 on the left and player 2 on the right. Each half is its own view, 540 art pixels tall at the same pixel scale
    /// as single player and half the picture wide (480x540 at 16:9, 960x540, a full 16:9 view, on a 32:9 screen; see
    /// <see cref="GameView"/>), so a half still shows a good stretch of the colony, and each camera follows its player
    /// like the single-player camera (centred, leaning toward the aim, stopping only at the map's edge). The main camera is player 1's (CameraFollow pauses while split); a second camera is made for
    /// player 2, and a composite (SplitComposite shader) puts the two side by side.
    /// </summary>
    [DefaultExecutionOrder(100)]   // after CameraFollow
    [RequireComponent(typeof(Camera))]
    public class SplitScreen : MonoBehaviour
    {
        const int Ppu = GameView.Ppu, HeightPixels = GameView.Height;
        const float HalfHeight = HeightPixels * 0.5f / Ppu;

        /// <summary>Each half's width in art pixels: half the view, which is wider on a wider screen.</summary>
        static int HalfWidthPixels => GameView.Width / 2;
        static float HalfWidth => HalfWidthPixels * 0.5f / Ppu;

        [SerializeField] Squad _squad;
        [SerializeField] Material _composite;
        [Tooltip("How far toward the aim point each camera leans, as a fraction of the distance (as CameraFollow).")]
        [SerializeField, Range(0f, 0.5f)] float _lookAhead = 0.25f;
        [Tooltip("The most each camera leans, in cells, while each half is narrower than a 16:9 view (a 16:9 or 21:9 screen); less than CameraFollow's, as the half is narrow.")]
        [SerializeField] float _maxLookAhead = 3f;
        [Tooltip("The most each camera leans when each half is a full 16:9 view or wider (a 32:9 screen), as CameraFollow.")]
        [SerializeField] float _fullViewLookAhead = 4f;
        [SerializeField] float _smoothTime = 0.15f;

        Camera _main, _second;
        PixelPerfectCamera _pixelPerfect;
        RenderTexture _textureA, _textureB;
        Canvas _canvas;
        RawImage _image;
        Material _material;
        bool _split;
        Vector3 _velocityA, _velocityB;
        // The cameras' smooth positions; the transforms get these snapped to the pixel grid. Smoothing from the
        // snapped positions instead fed the rounding back into the motion and made walking stutter.
        Vector3 _smoothA, _smoothB;

        static SplitScreen s_instance;

        /// <summary>The night tour is open before the night starts (local co-op): split already, so it shows each player's half.</summary>
        public static bool DuringTour { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetTour() => DuringTour = false;

        /// <summary>Whether the screen is split right now.</summary>
        public static bool Active => s_instance != null && s_instance._split;

        /// <summary>Player 2's camera while split (player 1's is the main camera), or null.</summary>
        public static Camera Player2Camera => Active ? s_instance._second : null;

        /// <summary>
        /// Where sounds are heard from: the camera in single player, the point between the players in co-op (so the
        /// sounds near either player are heard).
        /// </summary>
        public static Vector2 ListenerPoint
        {
            get
            {
                if (DevCoop && DevPlayers(out var devA, out var devB))
                {
                    return (devA + devB) * 0.5f;
                }
                if (s_instance != null && CoopPlayers.IsCoop && s_instance.TryPlayers(out var a, out var b))
                {
                    return (a.Marine.Position + b.Marine.Position) * 0.5f;
                }
                var camera = Camera.main;
                return camera != null ? (Vector2)camera.transform.position : Vector2.zero;
            }
        }

        /// <summary>Dev only (<c>AudioProbe</c>): two AI marines standing in for player 1 and player 2, so a night played
        /// by the AI squad can be heard as in single player (from player 1) or, with <see cref="DevCoop"/>, as in co-op.</summary>
        public static Marine DevPlayer1 { get; set; }
        public static Marine DevPlayer2 { get; set; }
        /// <summary>Dev only: sounds are heard as in co-op, from <see cref="DevPlayer1"/> and <see cref="DevPlayer2"/>.</summary>
        public static bool DevCoop { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDevPlayers()
        {
            DevPlayer1 = DevPlayer2 = null;
            DevCoop = false;
        }

        /// <summary>The dev stand-ins' positions, if both are alive.</summary>
        public static bool DevPlayers(out Vector2 a, out Vector2 b)
        {
            a = b = default;
            if (DevPlayer1 == null || DevPlayer2 == null || DevPlayer1.Health.IsDead || DevPlayer2.Health.IsDead)
            {
                return false;
            }
            a = DevPlayer1.Position;
            b = DevPlayer2.Position;
            return true;
        }

        /// <summary>The two players' marines in local co-op (both alive), for where sounds are heard from.</summary>
        public static bool CoopMarines(out Vector2 a, out Vector2 b)
        {
            if (DevCoop && DevPlayers(out a, out b))
            {
                return true;
            }
            a = b = default;
            if (s_instance == null || !CoopPlayers.IsCoop || !s_instance.TryPlayers(out var first, out var second))
            {
                return false;
            }
            a = first.Marine.Position;
            b = second.Marine.Position;
            return true;
        }

        /// <summary>
        /// A screen point (the mouse) in the world. While split it goes through that player's own half (player 1's on
        /// the left, player 2's on the right), kept to its edge when the pointer strays into the other half, so a
        /// player on the mouse always aims in their own view.
        /// </summary>
        public static Vector2 ScreenToWorld(Camera camera, Vector2 screen, int player = 0)
        {
            if (!Active)
            {
                return camera.ScreenToWorldPoint(screen);
            }
            var self = s_instance;
            Rect rect = UI.Letterbox.PixelRect;
            Vector2 uv = new((screen.x - rect.x) / rect.width, Mathf.Clamp01((screen.y - rect.y) / rect.height));
            bool left = player == 0;
            var view = left ? self._main : self._second;
            float x = Mathf.Clamp01(left ? uv.x * 2f : (uv.x - 0.5f) * 2f);
            return view.ViewportToWorldPoint(new Vector3(x, uv.y, 0f));
        }

        void Awake()
        {
            s_instance = this;
            // A tour left open when the scene was reloaded must not keep the next day shift split.
            DuringTour = false;
            _main = GetComponent<Camera>();
            _pixelPerfect = GetComponent<PixelPerfectCamera>();
        }

        void OnDestroy()
        {
            if (s_instance == this)
            {
                s_instance = null;
            }
            SetSplit(false);
            if (_textureA != null)
            {
                _textureA.Release();
                _textureB.Release();
            }
            if (_material != null)
            {
                Destroy(_material);
            }
        }

        /// <summary>Both players, each with a living marine.</summary>
        bool TryPlayers(out PlayerMarineInput a, out PlayerMarineInput b)
        {
            a = b = null;
            if (_squad == null || _squad.Players.Count < 2)
            {
                return false;
            }
            a = _squad.Players[0];
            b = _squad.Players[1];
            return a.Marine != null && b.Marine != null && !a.Marine.Health.IsDead && !b.Marine.Health.IsDead;
        }

        void LateUpdate()
        {
            var night = NightController.Instance;
            bool nightOn = DuringTour || (night != null && night.Current is NightController.State.Intro or NightController.State.Playing or NightController.State.Paused);
            if (!CoopPlayers.IsCoop || !nightOn || !TryPlayers(out var a, out var b))
            {
                SetSplit(false);
                return;
            }
            bool starting = !_split;
            SetSplit(true);
            FitTextures();
            if (starting)
            {
                // Each camera starts on its own player (time may be stopped, as during the night tour, so easing
                // from the shared camera would leave player 2's view on player 1).
                _smoothA = Target(_smoothA, a);
                _smoothB = Target(_smoothB, b);
            }
            _smoothA = Follow(_smoothA, a, ref _velocityA);
            _smoothB = Follow(_smoothB, b, ref _velocityB);
            _main.transform.position = Snap(_smoothA) + (Vector3)Feedback.ShakeOffset(a.Index);
            _second.transform.position = Snap(_smoothB) + (Vector3)Feedback.ShakeOffset(b.Index);
            var rect = UI.Letterbox.PixelRect;
            var r = _image.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = Vector2.zero;
            r.anchoredPosition = rect.position / _canvas.scaleFactor;
            r.sizeDelta = rect.size / _canvas.scaleFactor;
        }

        /// <summary>Like the single-player camera: on the player, leaning toward the aim, inside the map, on the pixel grid.</summary>
        Vector3 Follow(Vector3 from, PlayerMarineInput player, ref Vector3 velocity) =>
            Vector3.SmoothDamp(from, Target(from, player), ref velocity, _smoothTime);

        /// <summary>Where a player's camera heads: on the marine, leaning toward the aim, inside the map.</summary>
        Vector3 Target(Vector3 from, PlayerMarineInput player)
        {
            // The drawn (interpolated) position, not the physics one, which only moves at the physics rate.
            Vector2 marine = player.Marine.transform.position;
            float most = HalfWidthPixels >= 960 ? _fullViewLookAhead : _maxLookAhead;
            Vector2 target = marine + Vector2.ClampMagnitude((player.AimPoint - marine) * _lookAhead, most);
            var grid = ColonyGrid.Instance;
            if (grid != null)
            {
                Rect map = grid.WorldRect;
                target.x = map.width > HalfWidth * 2f ? Mathf.Clamp(target.x, map.xMin + HalfWidth, map.xMax - HalfWidth) : map.center.x;
                target.y = map.height > HalfHeight * 2f ? Mathf.Clamp(target.y, map.yMin + HalfHeight, map.yMax - HalfHeight) : map.center.y;
            }
            return new Vector3(target.x, target.y, from.z);
        }

        /// <summary>On the render texture's pixel grid, so the map doesn't shimmer.</summary>
        static Vector3 Snap(Vector3 p) => new(Mathf.Round(p.x * Ppu) / Ppu, Mathf.Round(p.y * Ppu) / Ppu, p.z);

        void SetSplit(bool split)
        {
            if (split == _split)
            {
                return;
            }
            _split = split;
            if (!split)
            {
                // Back to the one camera, picked up by CameraFollow where it is.
                if (_second != null)
                {
                    _second.enabled = false;
                }
                if (_main != null)
                {
                    _main.targetTexture = null;
                }
                if (_pixelPerfect != null)
                {
                    _pixelPerfect.enabled = true;
                }
                if (_canvas != null)
                {
                    _canvas.gameObject.SetActive(false);
                }
                return;
            }
            if (_second == null)
            {
                _textureA = NewTexture("Player 1 View");
                _textureB = NewTexture("Player 2 View");
                var go = new GameObject("Player 2 Camera");
                go.transform.SetParent(transform.parent, false);
                _second = go.AddComponent<Camera>();
                go.AddComponent<UniversalAdditionalCameraData>();
                _material = new Material(_composite);
                _material.SetTexture("_TexB", _textureB);
                var canvasObject = new GameObject("Split Screen", typeof(RectTransform));
                _canvas = canvasObject.AddComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = -100;   // under the HUD
                _image = new GameObject("Views", typeof(RectTransform)).AddComponent<RawImage>();
                _image.transform.SetParent(canvasObject.transform, false);
                _image.raycastTarget = false;
                _image.material = _material;
                _image.texture = _textureA;
            }
            // Same look as the main camera at the normal pixel scale (the PixelPerfectCamera is off while split). It
            // leaves custom matrices on the main camera, and CopyFrom would copy them, so they're reset.
            if (_pixelPerfect != null)
            {
                _pixelPerfect.enabled = false;
            }
            _second.CopyFrom(_main);
            _main.ResetProjectionMatrix();
            _main.ResetWorldToCameraMatrix();
            _second.ResetProjectionMatrix();
            _second.ResetWorldToCameraMatrix();
            _main.orthographicSize = _second.orthographicSize = HalfHeight;
            _main.targetTexture = _textureA;
            _second.targetTexture = _textureB;
            _main.rect = _second.rect = new Rect(0f, 0f, 1f, 1f);
            _velocityA = _velocityB = Vector3.zero;
            _smoothA = _smoothB = _main.transform.position;
            _second.transform.position = _main.transform.position;
            _second.enabled = true;
            _canvas.gameObject.SetActive(true);
        }

        /// <summary>Remakes the two views when the picture's shape changed (a window resized to or from ultrawide).</summary>
        void FitTextures()
        {
            if (_textureA == null || _textureA.width == HalfWidthPixels)
            {
                return;
            }
            _textureA.Release();
            _textureB.Release();
            _textureA = NewTexture("Player 1 View");
            _textureB = NewTexture("Player 2 View");
            _main.targetTexture = _textureA;
            _second.targetTexture = _textureB;
            _material.SetTexture("_TexB", _textureB);
            _image.texture = _textureA;
        }

        static RenderTexture NewTexture(string name)
        {
            var texture = new RenderTexture(HalfWidthPixels, HeightPixels, 24) { name = name, filterMode = FilterMode.Point };
            texture.Create();
            return texture;
        }
    }
}
