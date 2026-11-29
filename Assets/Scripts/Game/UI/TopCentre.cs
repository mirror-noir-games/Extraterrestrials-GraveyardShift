namespace GraveyardShift.UI
{
    /// <summary>
    /// The night HUD's top-centre column: the toast (wrapped, at most two lines) and under it the radio subtitle, both
    /// kept inside a centre band that stops short of the side task panel in the top-right corner (and the same distance
    /// from the left edge, so the text stays centred). Every top-centre text uses these numbers, so none of them can
    /// run into each other or into the panel. All in reference units of the picture-sized frame (see <see cref="UiScale"/>).
    /// </summary>
    public static class TopCentre
    {
        /// <summary>The side task panel's width and its distance from the frame's top and right edges.</summary>
        public const float PanelWidth = 460f, PanelMargin = 24f;
        /// <summary>The clear space between the band and the panel.</summary>
        public const float Gap = 24f;

        /// <summary>The toast hangs from here; it gets room for two lines of its size.</summary>
        public const float ToastTop = 40f, ToastLines = 2f;

        /// <summary>The width every top-centre text wraps in, for a frame <paramref name="frameWidth"/> wide.</summary>
        public static float BandWidth(float frameWidth) => frameWidth - 2f * (PanelWidth + PanelMargin + Gap);

        /// <summary>Where the radio subtitle starts: under the toast's two lines (one line = font size x line spacing).</summary>
        public static float SubtitleTop(float toastFontSize, float toastLineSpacing) => ToastTop + ToastLines * toastFontSize * toastLineSpacing + Gap * 0.5f;
    }
}
