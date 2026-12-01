using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RoManager.Core;
using Windows.Foundation;
using Windows.Graphics;
using Windows.UI;

namespace RoManager.App;

/**
 * Standalone account picker for a game slot. It shows the accounts that are
 * not bound yet in the same table style as the main dashboard and allows
 * binding several accounts at once.
 */
public sealed partial class AddGameAccountsWindow : Window
{
    const int Width = 640;
    const int Height = 540;

    public sealed class Result
    {
        public long[] Ids { get; init; } = Array.Empty<long>();
        public bool AddNew { get; init; }
    }

    readonly List<AccountInfo> _accounts;
    readonly HashSet<long> _selected = new();
    readonly TaskCompletionSource<Result> _result =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    string _query = "";
    bool _done;

    static readonly SolidColorBrush RowDivider = new(Color.FromArgb(0xFF, 0x1A, 0x1A, 0x1A));
    static readonly SolidColorBrush Muted = new(Color.FromArgb(0xFF, 0x88, 0x88, 0x88));
    static readonly SolidColorBrush CheckBorder = new(Color.FromArgb(0xFF, 0x44, 0x44, 0x44));
    static Color AccentColor => Appearance.AccentColor;

    public AddGameAccountsWindow(IEnumerable<AccountInfo> available)
    {
        InitializeComponent();
        _accounts = available?.ToList() ?? new List<AccountInfo>();
        FontScale.Apply(Content as DependencyObject);

        ApplyLanguage();
        Rebuild();

        WindowChrome.ApplyDark(this);
        WindowChrome.SetOwner(this, App.Window);

        if (AppWindow is { } window)
        {
            int width = (int)Math.Round(Width * FontScale.Current);
            int height = (int)Math.Round(Height * FontScale.Current);
            var area = DisplayArea.GetFromWindowId(window.Id, DisplayAreaFallback.Primary);
            width = Math.Min(width, (int)(area.WorkArea.Width * 0.92));
            height = Math.Min(height, (int)(area.WorkArea.Height * 0.92));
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

        ListScroll.Loaded += (_, _) =>
        {
            ListBar.Attach(ListScroll);
            SearchBox.Focus(FocusState.Programmatic);
        };
        Closed += (_, _) => Finish(new Result());
    }

    void ApplyLanguage()
    {
        var s = Strings.I;
        Title = s["dash.addAccountsTitle"];
        HeadingText.Text = s["dash.addAccountsTitle"];
        SearchBox.PlaceholderText = s["dash.addAccountsSearch"];
        ColName.Text = s["dash.colAccount"];
        ColLast.Text = s["dash.colLast"];
        AddSelectedText.Text = s["dash.addAccountsSelected"];
        AddNewButton.Content = s["dash.gameNewAccount"];
        CancelButton.Content = s["common.cancel"];
        EmptyText.Text = s["dash.addAccountsEmpty"];
    }

    /** true-result carries the chosen account ids, or a request to add a new one. */
    public Task<Result> ShowAsync()
    {
        Activate();
        return _result.Task;
    }

    void Finish(Result result)
    {
        if (_done) return;
        _done = true;
        _result.TrySetResult(result);
    }

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _query = SearchBox.Text ?? "";
        Rebuild();
    }

    List<AccountInfo> Filtered()
    {
        var query = (_query ?? "").Trim();
        if (string.IsNullOrEmpty(query)) return _accounts;
        return _accounts.Where(a =>
            (a.Name ?? "").Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
    }

    void Rebuild()
    {
        var visible = Filtered();
        ListHost.Children.Clear();

        foreach (var account in visible)
            ListHost.Children.Add(BuildRow(account));

        EmptyText.Text = _accounts.Count == 0
            ? Strings.I["dash.addAccountsEmpty"]
            : Strings.I["dash.notFound"];
        EmptyText.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        ListHost.Children.Add(new Border { Height = 8 });
        FontScale.Apply(ListHost);
        UpdateControls();
    }

    FrameworkElement BuildRow(AccountInfo account)
    {
        bool selected = _selected.Contains(account.Id);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var box = CheckBoxVisual(selected);
        Grid.SetColumn(box, 0);
        grid.Children.Add(box);

        var name = new TextBlock
        {
            Text = string.IsNullOrEmpty(account.Name) ? "—" : account.Name,
            Foreground = new SolidColorBrush(Colors.White),
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 10, 0),
        };
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);

        var last = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(account.LastOnline) ? "—" : account.LastOnline,
            Foreground = Muted,
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        Grid.SetColumn(last, 2);
        grid.Children.Add(last);

        var row = new Border
        {
            Padding = new Thickness(12, 11, 10, 11),
            BorderBrush = RowDivider,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Background = selected
                ? WaveBrush(Color.FromArgb(0x33, AccentColor.R, AccentColor.G, AccentColor.B))
                : new SolidColorBrush(Colors.Transparent),
            Child = grid,
            Tag = account.Id,
            Margin = new Thickness(0, 0, 8, 0),
        };
        row.Tapped += (_, e) =>
        {
            e.Handled = true;
            if (!_selected.Remove(account.Id)) _selected.Add(account.Id);
            Rebuild();
        };
        return row;
    }

    static Border CheckBoxVisual(bool selected)
    {
        var box = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1.5),
            BorderBrush = selected ? new SolidColorBrush(AccentColor) : CheckBorder,
            Background = selected ? new SolidColorBrush(AccentColor) : new SolidColorBrush(Colors.Transparent),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        if (selected)
        {
            box.Child = new FontIcon
            {
                Glyph = "\uE73E",
                FontSize = 10,
                Foreground = new SolidColorBrush(Colors.White),
            };
        }
        return box;
    }

    void OnToggleAll(object sender, TappedRoutedEventArgs e)
    {
        e.Handled = true;
        var visible = Filtered();
        bool all = visible.Count > 0 && visible.All(a => _selected.Contains(a.Id));
        if (all)
        {
            foreach (var account in visible) _selected.Remove(account.Id);
        }
        else
        {
            foreach (var account in visible) _selected.Add(account.Id);
        }
        Rebuild();
    }

    void UpdateControls()
    {
        var visible = Filtered();
        bool all = visible.Count > 0 && visible.All(a => _selected.Contains(a.Id));
        CheckAllBox.BorderBrush = all
            ? new SolidColorBrush(AccentColor)
            : CheckBorder;
        CheckAllBox.Background = all
            ? new SolidColorBrush(AccentColor)
            : new SolidColorBrush(Colors.Transparent);
        CheckAllBox.Child = all
            ? new FontIcon
            {
                Glyph = "\uE73E",
                FontSize = 10,
                Foreground = new SolidColorBrush(Colors.White),
            }
            : null;

        AddSelectedButton.IsEnabled = _selected.Count > 0;
        AddSelectedText.Text = _selected.Count == 0
            ? Strings.I["dash.addAccountsSelected"]
            : Strings.I.F("dash.addAccountsSelectedCount", _selected.Count);
    }

    static LinearGradientBrush WaveBrush(Color color)
    {
        byte a = color.A;
        return new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
            GradientStops =
            {
                new GradientStop { Color = Color.FromArgb(0, color.R, color.G, color.B), Offset = 0 },
                new GradientStop { Color = Color.FromArgb(a, color.R, color.G, color.B), Offset = 0.15 },
                new GradientStop { Color = Color.FromArgb(a, color.R, color.G, color.B), Offset = 0.85 },
                new GradientStop { Color = Color.FromArgb(0, color.R, color.G, color.B), Offset = 1 },
            },
        };
    }

    void OnAddSelected(object sender, RoutedEventArgs e)
    {
        if (_selected.Count == 0) return;
        Finish(new Result { Ids = _selected.ToArray() });
        Close();
    }

    void OnAddNew(object sender, RoutedEventArgs e)
    {
        Finish(new Result { AddNew = true });
        Close();
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close();
}
