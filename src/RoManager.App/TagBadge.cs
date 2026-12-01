using Microsoft.UI.Text;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RoManager.Core;
using Windows.UI;

namespace RoManager.App;

/**
 * Builds the compact coloured badge that represents a game: a small rounded
 * rectangle containing the custom 4-character tag. The tooltip carries the
 * full game name so the short tag stays readable.
 */
static class TagBadge
{
    public static Color ParseColor(string hex)
    {
        if (!AppearanceConfig.IsHex(hex)) hex = AppearanceConfig.DefaultAccent;
        return Color.FromArgb(0xFF,
            Convert.ToByte(hex.Substring(1, 2), 16),
            Convert.ToByte(hex.Substring(3, 2), 16),
            Convert.ToByte(hex.Substring(5, 2), 16));
    }

    /** Black text on light accents, white on dark ones. */
    static Brush ForegroundFor(Color color)
    {
        double luminance = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;
        return new SolidColorBrush(luminance > 0.62
            ? Color.FromArgb(0xFF, 0x10, 0x12, 0x16)
            : Colors.White);
    }

    public static Border Create(GameEntry game, bool withTooltip = true)
    {
        var color = ParseColor(game.DisplayColor);
        var badge = new Border
        {
            Height = 19,
            MinWidth = 26,
            Padding = new Thickness(3, 0, 3, 0),
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(color),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = game.DisplayTag,
                FontSize = 9,
                FontWeight = FontWeights.SemiBold,
                CharacterSpacing = 20,
                Foreground = ForegroundFor(color),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        if (withTooltip && !string.IsNullOrWhiteSpace(game.Name))
            ToolTipService.SetToolTip(badge, game.Name);
        return badge;
    }

    /** Neutral badge used for the "more tags" ellipsis. */
    public static Border More(int hiddenCount)
    {
        var badge = new Border
        {
            Height = 19,
            MinWidth = 18,
            Padding = new Thickness(2, 0, 2, 0),
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "...",
                FontSize = 9,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xC8, 0xC8, 0xC8)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        ToolTipService.SetToolTip(badge, Strings.I.F("dash.tagsMore", hiddenCount));
        return badge;
    }
}
