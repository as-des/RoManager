using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RoManager.Core;
using Windows.Graphics;

namespace RoManager.App;

/**
 * Standalone add-game window for the games mode. It only collects a place id
 * (or a game link), resolves the name and artwork through GameCatalog and
 * stores the slot in the vault; the dashboard reloads on close.
 */
public sealed partial class AddGameWindow : Window
{
    const int Width = 470;
    const int Height = 300;

    bool _busy;

    public AddGameWindow()
    {
        InitializeComponent();
        FontScale.Apply(Content as DependencyObject);

        ApplyLanguage();

        WindowChrome.ApplyDark(this);
        WindowChrome.SetOwner(this, App.Window);

        if (AppWindow is { } window)
        {
            int width = (int)Math.Round(Width * FontScale.Current);
            int height = (int)Math.Round(Height * FontScale.Current);
            window.Resize(new SizeInt32(width, height));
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
                int x = main.Position.X + (main.Size.Width - width) / 2;
                int y = main.Position.Y + (main.Size.Height - height) / 2;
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
        AddText.Text = s["addGame.add"];
        CancelButton.Content = s["common.cancel"];
        IdBox.PlaceholderText = s["addGame.hint"];
    }

    void OnIdChanged(object sender, TextChangedEventArgs e)
    {
        if (_busy) return;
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
