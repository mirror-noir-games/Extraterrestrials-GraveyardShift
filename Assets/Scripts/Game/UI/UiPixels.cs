namespace GraveyardShift.UI
{
    /// <summary>
    /// The size UI pixel art is drawn at: 2 reference units per art pixel, the same as the map's pixels (the 960x540
    /// view at 1080p), so the HUD and the game share one pixel size: 2 screen pixels at 1080p, 4 at 4K. (Until
    /// 2026-11-09 it was 3; layouts written in that unit use NightSceneBuilder.LayoutPx.)
    /// </summary>
    public static class UiPixels
    {
        public const float Size = 2f;

        /// <summary>Image.pixelsPerUnitMultiplier for a 16-PPU sprite on a canvas at 100 reference pixels per unit.</summary>
        public const float Multiplier = 100f / 16f / Size;
    }
}
