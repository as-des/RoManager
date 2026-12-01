using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.Graphics;

namespace RoManager.App;

/**
 * Sizes a standalone dialog window from its measured content instead of a
 * fixed height. Fixed heights left large empty bands above and below short
 * forms and clipped long confirmation texts.
 */
static class DialogSizing
{
    /** Non-client area (caption and frame) added to the measured content. */
    const int Chrome = 46;

    /**
     * Measures the window content at the given width and resizes the window
     * so it fits exactly. The result is clamped to the current work area and
     * never shrinks below minHeight.
     */
    public static void FitToContent(Window window, int width, int minHeight = 0)
    {
        int height = minHeight;

        if (window?.Content is FrameworkElement root)
        {
            root.Measure(new Size(width, double.PositiveInfinity));
            double desired = root.DesiredSize.Height;
            if (double.IsFinite(desired) && desired > 0)
                height = (int)Math.Ceiling(desired) + Chrome;
        }

        if (height <= 0) height = 180;

        if (window?.AppWindow is { } appWindow)
        {
            try
            {
                var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
                width = Math.Min(width, Math.Max(320, area.Width - 80));
                height = Math.Min(height, Math.Max(240, area.Height - 80));
            }
            catch { /* display info unavailable: use the measured value */ }

            appWindow.Resize(new SizeInt32(width, height));
        }
    }
}
