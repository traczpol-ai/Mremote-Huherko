using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace HuherkoRemote.UI.Panels
{
    [SupportedOSPlatform("windows")]
    internal static class FloatWindowBounds
    {
        /// <summary>Moves and shrinks the bounds into the screen that shows most of them. The screen can be gone meanwhile.</summary>
        internal static Rectangle KeepOnScreen(Rectangle bounds) =>
            KeepOnScreen(bounds, Screen.AllScreens.Select(screen => screen.WorkingArea).ToList(), (Screen.PrimaryScreen ?? Screen.AllScreens[0]).WorkingArea);

        /// <param name="primary">The screen for bounds that are on none</param>
        internal static Rectangle KeepOnScreen(Rectangle bounds, IReadOnlyList<Rectangle> screens, Rectangle primary)
        {
            Rectangle best = screens.OrderByDescending(screen => Overlap(screen, bounds)).FirstOrDefault(primary);
            bool isVisible = Overlap(best, bounds) > 0;
            if (!isVisible) best = primary;

            int width = Math.Min(bounds.Width, best.Width);
            int height = Math.Min(bounds.Height, best.Height);
            return isVisible
                ? new Rectangle(Math.Clamp(bounds.X, best.Left, best.Right - width), Math.Clamp(bounds.Y, best.Top, best.Bottom - height), width, height)
                : new Rectangle(best.Left + (best.Width - width) / 2, best.Top + (best.Height - height) / 2, width, height);
        }

        private static long Overlap(Rectangle screen, Rectangle bounds)
        {
            Rectangle common = Rectangle.Intersect(screen, bounds);
            return (long)common.Width * common.Height;
        }
    }
}
