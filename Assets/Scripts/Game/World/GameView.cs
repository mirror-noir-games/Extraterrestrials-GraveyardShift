using GraveyardShift.UI;
using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// How much of the map the night camera shows, in art pixels: always 540 tall (34 cells), and as wide as the
    /// picture's shape allows, from 960 at 16:9 to 1920 at 32:9 (see <see cref="Letterbox"/>). At 1080p one art pixel is
    /// exactly 2x2 screen pixels on every one of those shapes.
    /// </summary>
    public static class GameView
    {
        public const int Ppu = 16;
        public const int Height = 540;

        /// <summary>The view's width in art pixels for the current picture shape (even, so split-screen halves are whole).</summary>
        public static int Width
        {
            get
            {
                int width = Mathf.RoundToInt(Height * Letterbox.Aspect);
                return width - width % 2;
            }
        }
    }
}
