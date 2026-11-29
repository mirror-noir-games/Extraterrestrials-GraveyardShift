using System;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Scales a canvas in whole steps of the 640x360 pixel-art base, so the UI's pixel art stays crisp. The layout is
    /// made for 1920x1080 (step 3, scale 1); the step is how many times 640x360 fits on the screen: 720p is step 2
    /// (scale 2/3), 1440p step 4, 4K step 6. On a window between steps the UI is fitted instead (see CrispShare). The
    /// canvas is therefore always at least 1920x1080 reference units, so a centred 1920x1080 frame (the day shift,
    /// How to play) fits on any screen shape, with the rest left around it. Frames drawn at 3 reference units per art
    /// pixel land on whole screen pixels at every step.
    ///
    /// The game is shown at 16:9 to 32:9 (see <see cref="Letterbox"/>): everything on the canvas goes into a centred
    /// frame the size of the picture, never out into the black bars. On an ultrawide screen the frame is wider than
    /// 1920 reference units, so corner-anchored HUD pieces sit at the picture's corners and centred menus stay centred.
    /// Children added to the canvas later are moved into it as they arrive.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class UiScale : MonoBehaviour
    {
        public const int ReferenceStep = 3;

        /// <summary>The current step (1 = 640x360, 3 = 1080p); 0 between steps, where <see cref="Factor"/> is fitted instead.</summary>
        public static int Step { get; private set; } = ReferenceStep;

        /// <summary>Screen pixels per reference unit.</summary>
        public static float Factor { get; private set; } = 1f;

        /// <summary>
        /// A whole step is used when it's at least this share of the scale that would just fit 1920x1080; on screens
        /// between steps (an odd window size) the UI is scaled to fit instead, a little softer but not tiny.
        /// </summary>
        const float CrispShare = 0.8f;

        /// <summary>Raised when the step changes (the window or resolution changed).</summary>
        public static event Action Changed;

        CanvasScaler _scaler;
        RectTransform _frame;

        /// <summary>The picture-sized frame everything on this canvas lives in. Code that clears a screen by destroying
        /// children must clear this, never the canvas itself (that would destroy the frame).</summary>
        public RectTransform Content => _frame;

        // Domain reload may be off, so statics are reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Step = ReferenceStep;
            Factor = 1f;
            Changed = null;
        }

        /// <summary>Adds the canvas scaler (if missing) and this component to a new canvas.</summary>
        public static void AddTo(GameObject canvas)
        {
            if (canvas.GetComponent<CanvasScaler>() == null)
            {
                canvas.AddComponent<CanvasScaler>();
            }
            canvas.AddComponent<UiScale>();
        }

        public static int StepFor(int width, int height) =>
            Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(width / 640f, height / 360f)));

        /// <summary>The step and scale for a screen size (step 0 when the scale is fitted between steps).</summary>
        public static (int step, float factor) ScaleFor(int width, int height)
        {
            float fit = Mathf.Min(width / 1920f, height / 1080f);
            int step = StepFor(width, height);
            float crisp = step / (float)ReferenceStep;
            return crisp >= fit * CrispShare ? (step, crisp) : (0, fit);
        }

        void Awake()
        {
            _scaler = GetComponent<CanvasScaler>();
            if (_scaler == null)
            {
                _scaler = gameObject.AddComponent<CanvasScaler>();
            }
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            _scaler.referencePixelsPerUnit = 100f;
            _frame = new GameObject("16:9 Frame", typeof(RectTransform)).GetComponent<RectTransform>();
            _frame.SetParent(transform, false);
            _frame.anchorMin = _frame.anchorMax = _frame.pivot = new Vector2(0.5f, 0.5f);
            AdoptChildren();
            Refresh();
        }

        void Update() => Refresh();

        void OnTransformChildrenChanged() => AdoptChildren();

        /// <summary>Moves everything on the canvas into the 16:9 frame, in the same order.</summary>
        void AdoptChildren()
        {
            if (_frame == null)
            {
                return;
            }
            for (int i = 0; i < transform.childCount;)
            {
                var child = transform.GetChild(i);
                if (child == _frame)
                {
                    i++;
                    continue;
                }
                child.SetParent(_frame, false);
            }
        }

        void Refresh()
        {
            var (step, factor) = ScaleFor(Letterbox.Width, Letterbox.Height);
            if (step != Step || !Mathf.Approximately(factor, Factor))
            {
                Step = step;
                Factor = factor;
                Changed?.Invoke();
            }
            if (!Mathf.Approximately(_scaler.scaleFactor, Factor))
            {
                _scaler.scaleFactor = Factor;
            }
            var size = new Vector2(Letterbox.Width, Letterbox.Height) / Factor;
            if (_frame != null && _frame.sizeDelta != size)
            {
                _frame.sizeDelta = size;
            }
        }
    }
}
