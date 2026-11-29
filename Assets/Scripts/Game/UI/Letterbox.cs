using GraveyardShift.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Fits the game to any screen or window shape. The picture is at least 16:9 and at most 32:9: a 16:9, 21:9 or
    /// 32:9 screen is filled completely; a taller screen (16:10, 4:3) gets black bars above and below, an even wider one
    /// at the sides.
    ///
    /// - The game cameras draw only into the centred <see cref="PixelRect"/>. At night the Pixel Perfect Camera's
    ///   reference width follows the picture's shape (<see cref="GameView"/>: 540 art pixels tall, wider on a wider
    ///   screen), so a wide screen shows more of the map at the same pixel size. The day shift's map view turns the
    ///   Pixel Perfect Camera off, so the rect is set here too.
    /// - A camera behind them clears the whole screen to black, so the bars stay black.
    /// - Every UI canvas keeps its content in a frame the size of the picture (see UiScale), so the HUD's corners sit
    ///   at the picture's corners and the menus stay centred.
    /// </summary>
    public class Letterbox : MonoBehaviour
    {
        public const float MinAspect = 16f / 9f;
        public const float MaxAspect = 32f / 9f;

        /// <summary>The picture's shape (width / height), between <see cref="MinAspect"/> and <see cref="MaxAspect"/>.</summary>
        public static float Aspect
        {
            get
            {
                var r = PixelRect;
                return r.height > 0f ? r.width / r.height : MinAspect;
            }
        }

        static Letterbox s_instance;
        Camera _bars;

        /// <summary>The centred picture on the screen, in pixels (whole and even, so pixel art stays on the grid).</summary>
        public static Rect PixelRect
        {
            get
            {
                int width = Screen.width, height = Screen.height;
                int w = width, h = height;
                if (width > height * MaxAspect)
                {
                    w = Mathf.RoundToInt(height * MaxAspect);
                }
                else if (width < height * MinAspect)
                {
                    h = Mathf.RoundToInt(width / MinAspect);
                }
                w -= w % 2;
                h -= h % 2;
                return new Rect((width - w) / 2, (height - h) / 2, w, h);
            }
        }

        /// <summary>Width and height of the picture, in screen pixels.</summary>
        public static int Width => (int)PixelRect.width;
        public static int Height => (int)PixelRect.height;

        /// <summary>The picture as a camera viewport (0-1).</summary>
        public static Rect Viewport
        {
            get
            {
                var r = PixelRect;
                return new Rect(r.x / Screen.width, r.y / Screen.height, r.width / Screen.width, r.height / Screen.height);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init() => Ensure();

        static Letterbox Ensure()
        {
            // Domain reload may be off: a Letterbox from an earlier play session is gone, so make a new one.
            if (s_instance == null)
            {
                var go = new GameObject("Letterbox");
                DontDestroyOnLoad(go);
                s_instance = go.AddComponent<Letterbox>();
                s_instance.Build();
            }
            return s_instance;
        }

        void Build()
        {
            _bars = new GameObject("Bars Camera").AddComponent<Camera>();
            _bars.transform.SetParent(transform, false);
            _bars.depth = -100f;
            _bars.cullingMask = 0;
            _bars.clearFlags = CameraClearFlags.SolidColor;
            _bars.backgroundColor = Color.black;
            _bars.orthographic = true;
            Apply();
        }

        void LateUpdate() => Apply();

        void Apply()
        {
            var viewport = Viewport;
            int viewWidth = GameView.Width;
            foreach (var camera in Camera.allCameras)
            {
                // Cameras rendering to a texture keep their own rect.
                if (camera != _bars && camera.targetTexture == null && camera.rect != viewport)
                {
                    camera.rect = viewport;
                }
                // The night camera shows as much more of the map as the screen is wider (dev scenes at other
                // resolutions are left alone).
                if (camera.TryGetComponent(out PixelPerfectCamera pixelPerfect) && pixelPerfect.refResolutionY == GameView.Height
                    && pixelPerfect.refResolutionX != viewWidth)
                {
                    pixelPerfect.refResolutionX = viewWidth;
                }
            }
        }
    }
}
