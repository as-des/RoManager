using Microsoft.UI.Text;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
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

    /** Neutral counter badge: shows how many games the account is bound to. */
    public static Border Count(IReadOnlyList<GameEntry> games)
    {
        var foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xC8, 0xC8, 0xC8));
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 3,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        content.Children.Add(new FontIcon
        {
            Glyph = "\uE8EC",
            FontSize = 9,
            Foreground = foreground,
            VerticalAlignment = VerticalAlignment.Center,
        });
        content.Children.Add(new TextBlock
        {
            Text = games.Count.ToString(),
            FontSize = 9,
            FontWeight = FontWeights.SemiBold,
            Foreground = foreground,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var badge = new Border
        {
            Height = 19,
            MinWidth = 28,
            Padding = new Thickness(5, 0, 6, 0),
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = content,
        };

        var tip = new ToolTip
        {
            Content = BuildTagGrid(games),
            Placement = PlacementMode.Top,
            Style = (Style)Application.Current.Resources["AppTagToolTip"],
        };
        ToolTipService.SetToolTip(badge, tip);
        return badge;
    }

    /** Tag grid for the tooltip: up to three badges per row, as many rows as needed. */
    static FrameworkElement BuildTagGrid(IReadOnlyList<GameEntry> games)
    {
        var grid = new Grid
        {
            Padding = new Thickness(2),
            RowSpacing = 5,
            ColumnSpacing = 5,
            MaxWidth = 300,
        };
        for (int c = 0; c < 3; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        int rows = (games.Count + 2) / 3;
        for (int r = 0; r < rows; r++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int i = 0; i < games.Count; i++)
        {
            var badge = Create(games[i]);
            badge.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetRow(badge, i / 3);
            Grid.SetColumn(badge, i % 3);
            grid.Children.Add(badge);
        }
        return grid;
    }
}
