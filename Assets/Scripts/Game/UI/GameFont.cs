using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// The game's one UI font: Press Start 2P (Resources/Fonts, SIL Open Font License), or Unity's
    /// built-in font if it's missing. Sizes in code are written for a proportional font; the pixel
    /// font's glyphs are a full em wide, so <see cref="Size"/> scales them down to the same width.
    /// </summary>
    public static class GameFont
    {
        const float PixelScale = 0.6f;
        static Font _font;
        static bool _pixel;

        public static Font Font
        {
            get
            {
                if (_font == null)
                {
                    _font = Resources.Load<Font>("Fonts/PressStart2P-Regular");
                    _pixel = _font != null;
                    if (!_pixel)
                    {
                        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    }
                }
                return _font;
            }
        }

        /// <summary>The pixel-font size at 1080p for a size tuned for a proportional font, on a 4-pixel step.</summary>
        public static int Size(int size)
        {
            _ = Font;
            return _pixel ? Crisp(size * PixelScale, 1f) : size;
        }

        /// <summary>
        /// The font size (in reference units) for <paramref name="size"/> at the current UI step: on screen it lands on
        /// a multiple of 4 pixels, at least 12 pixels at 1080p (8 at 720p).
        /// </summary>
        public static int Crisp(float size) => Crisp(size, UiScale.Factor);

        static int Crisp(float size, float factor)
        {
            _ = Font;
            if (!_pixel)
            {
                return Mathf.RoundToInt(size);
            }
            float screen = Mathf.Max(12f * factor, size * factor);
            screen = Mathf.Max(4f, Mathf.Round(screen / 4f) * 4f);
            return Mathf.RoundToInt(screen / factor);
        }

        /// <summary>
        /// Sets the font, the size (kept crisp at every UI scale by a <see cref="PixelText"/>) and, for the pixel font, a
        /// looser line spacing.
        /// </summary>
        public static void Apply(Text text, int size)
        {
            text.font = Font;
            text.lineSpacing = _pixel ? 1.4f : 1f;
            float reference = _pixel ? size * PixelScale : size;
            var pixel = text.GetComponent<PixelText>();
            if (pixel == null)
            {
                pixel = text.gameObject.AddComponent<PixelText>();
            }
            pixel.Size = reference;
        }
    }
}
