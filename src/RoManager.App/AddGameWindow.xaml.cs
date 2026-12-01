using Microsoft.UI.Windowing;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RoManager.Core;
using Windows.Graphics;
using Windows.UI;

namespace RoManager.App;

/**
 * Standalone add-game window for the games mode. It collects a place id (or a
 * game link), the custom 4-character tag and its accent colour, resolves the
 * name and artwork through GameCatalog and stores the slot in the vault; the
 * dashboard reloads on close.
 */
public sealed partial class AddGameWindow : Window
{
    const int Width = 470;

    readonly List<(Button Button, string Hex)> _swatches = new();
    string _tagColor = GameCatalog.TagPalette[0];
    bool _busy;
    bool _syncingTag;

    public AddGameWindow()
    {
        InitializeComponent();

        BuildSwatches();
        ApplyLanguage();

        WindowChrome.ApplyDark(this);
        WindowChrome.SetOwner(this, App.Window);

        if (AppWindow is { } window)
        {
            DialogSizing.FitToContent(this, Width);
            var iconPath = Path.Combine(AppContext.BaseDirectory, "app.ico");
            if (File.Exists(iconPath)) window.SetIcon(iconPath);
            if (window.Presenter is OverlappedPresenter presenter)
            {
                presenter.IsResizable = false;
                presenter.IsMaximizable = false;
                presenter.IsMinimizable = false;
            }

            if (App.Window?.AppWindow is { } main)
            {
                int x = main.Position.X + (main.Size.Width - window.Size.Width) / 2;
                int y = main.Position.Y + (main.Size.Height - window.Size.Height) / 2;
                window.Move(new PointInt32(Math.Max(0, x), Math.Max(0, y)));
            }
        }

        IdBox.Loaded += (_, _) => IdBox.Focus(FocusState.Programmatic);
    }

    public void ApplyLanguage()
    {
        var s = Strings.I;
        Title = s["addGame.title"];
        IdLabel.Text = s["addGame.idLabel"];
        HintText.Text = s["addGame.hint"];
        TagLabel.Text = s["addGame.tagLabel"];
        TagHint.Text = s["addGame.tagHint"];
        ColorLabel.Text = s["addGame.colorLabel"];
        AddText.Text = s["addGame.add"];
        CancelButton.Content = s["common.cancel"];
        IdBox.PlaceholderText = s["addGame.hint"];
        TagBox.PlaceholderText = s["addGame.tagPlaceholder"];
    }

    void BuildSwatches()
    {
        ColorSwatches.Children.Clear();
        _swatches.Clear();

        foreach (var hex in GameCatalog.TagPalette)
        {
            var button = new Button
            {
                Width = 30,
                Height = 30,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(TagBadge.ParseColor(hex)),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            };
            AutomationProperties.SetAutomationId(button, "GameTagColor_" + hex.TrimStart('#'));
            ToolTipService.SetToolTip(button, hex);
            button.Click += (_, _) => SelectColor(hex);
            _swatches.Add((button, hex));
            ColorSwatches.Children.Add(button);
        }

        SelectColor(_tagColor);
    }

    void SelectColor(string hex)
    {
        _tagColor = hex;
        foreach (var (button, swatchHex) in _swatches)
        {
            bool active = swatchHex == hex;
            button.BorderThickness = new Thickness(active ? 2.5 : 1);
            button.BorderBrush = new SolidColorBrush(active
                ? Colors.White
                : Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        }
    }

    void OnIdChanged(object sender, TextChangedEventArgs e)
    {
        if (_busy) return;
        ShowStatus("");
    }

    void OnTagChanged(object sender, TextChangedEventArgs e)
    {
        if (_busy || _syncingTag) return;

        var text = TagBox.Text ?? "";
        var upper = text.ToUpperInvariant();
        if (upper != text)
        {
            _syncingTag = true;
            int caret = TagBox.SelectionStart;
            TagBox.Text = upper;
            TagBox.SelectionStart = Math.Min(caret, upper.Length);
            _syncingTag = false;
        }

        ShowStatus("");
    }

    async void OnAdd(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        var placeId = GameCatalog.ParsePlaceId(IdBox.Text);
        if (placeId == null)
        {
            ShowStatus(Strings.I["addGame.badId"], danger: true);
            return;
        }

        var tag = (TagBox.Text ?? "").Trim().ToUpperInvariant();
        if (tag.Length != 4 || tag.Any(char.IsWhiteSpace))
        {
            ShowStatus(Strings.I["addGame.badTag"], danger: true);
            TagBox.Focus(FocusState.Programmatic);
            return;
        }

        if (Vault.FindGame(placeId) != null)
        {
            ShowStatus(Strings.I["addGame.exists"], danger: true);
            return;
        }

        SetBusy(true);
        ShowStatus(Strings.I["addGame.checking"]);

        var (entry, err) = await Task.Run(() => GameCatalog.Resolve(placeId));

        if (!string.IsNullOrEmpty(err) || string.IsNullOrEmpty(entry.Name))
        {
            SetBusy(false);
            ShowStatus(Strings.I["addGame.noName"] + " " + err, danger: true);
            return;
        }

        entry.Tag = tag;
        entry.TagColor = _tagColor;
        Vault.AddGame(entry);
        SetBusy(false);
        Close();
    }

    void SetBusy(bool busy)
    {
        _busy = busy;
        BusyRing.IsActive = busy;
        AddButton.IsEnabled = !busy;
        CancelButton.IsEnabled = !busy;
        IdBox.IsEnabled = !busy;
        TagBox.IsEnabled = !busy;
        ColorSwatches.IsHitTestVisible = !busy;
        ColorSwatches.Opacity = busy ? 0.45 : 1;
    }

    void ShowStatus(string text, bool danger = false)
    {
        StatusText.Text = text;
        StatusText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        StatusText.Foreground = danger
            ? (Brush)Application.Current.Resources["AppDanger"]
            : (Brush)Application.Current.Resources["AppMuted"];
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close();
}
