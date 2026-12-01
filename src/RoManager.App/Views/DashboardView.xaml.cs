using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using RoManager.App.Controls;
using RoManager.Core;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace RoManager.App.Views;

/**
 * Dashboard as in 2.1.0: the account table and a right-hand
 * "Actions" -> "Account controls" column. Settings open from a
 * single button in the header.
 */
public sealed partial class DashboardView : UserControl
{
    readonly HashSet<long> _selected = new();
    int _lastIndex = -1;
    string _manageMode; // game | player
    bool _dialogOpen;
    bool _animateManageCollapse;
    AddAccountWindow _addWindow;
    AddGameWindow _addGameWindow;

    /** game placeId -> selected account id, plus the open slot and search query. */
    readonly Dictionary<string, long> _gameSelection = new();
    readonly List<FrameworkElement> _gameTiles = new();
    string _gamesQuery = "";
    string _openGameId;
    bool _gameMode;

    /** Accounts in the current display order (search, favourites, sorting). */
    readonly List<AccountInfo> _view = new();
    string _query = "";
    string _sortColumn = "";
    bool _sortDesc;

    public event Action LogoutRequested;
    public event Action SettingsRequested;

    /** Accent comes from the theme and can be changed in Settings. */
    static Color AccentColor => Appearance.AccentColor;

    static readonly SolidColorBrush RowDivider = new(Color.FromArgb(0xFF, 0x1A, 0x1A, 0x1A));
    /** Row hover highlight: the same wave as the selection, but grey. */
    static readonly Brush RowHover = WaveBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush MutedBrush = new(Color.FromArgb(0xFF, 0x88, 0x88, 0x88));
    static readonly SolidColorBrush TextBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush SubtleBrush = new(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush CheckBorder = new(Color.FromArgb(0xFF, 0x44, 0x44, 0x44));
    static readonly SolidColorBrush TabActiveBg = new(Color.FromArgb(0xFF, 0x1A, 0x1D, 0x24));
    static readonly SolidColorBrush TabActiveFg = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush TabIdleFg = new(Color.FromArgb(0xFF, 0xAA, 0xAA, 0xAA));
    static readonly SolidColorBrush GameCardBg = new(Color.FromArgb(0xFF, 0x14, 0x16, 0x1B));
    static readonly SolidColorBrush GameCardBorder = new(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

    public DashboardView()
    {
        InitializeComponent();
        ApplyColumnVisibility();
        ApplyLanguage();
        ApplyGameMode();
        Loaded += (_, _) =>
        {
            ApplyResponsiveLayout();
            AccountsBar.Attach(AccountsScroll);
            GamesBar.Attach(GamesScroll);
            LayoutGameTiles();
        };
        SizeChanged += (_, _) => ApplyResponsiveLayout();
        GamesGrid.SizeChanged += (_, _) => LayoutGameTiles();

        // The accent only changes computed elements (checkmarks, row highlights);
        // theme brushes update themselves.
        UiEvents.AppearanceChanged += () => DispatcherQueue.TryEnqueue(() =>
        {
            if (!IsLoaded) return;
            Reload();
            ApplyManageLayout(animate: false);
        });

        // Column visibility is changed from Settings and applied immediately.
        DashboardPrefs.Changed += () => DispatcherQueue.TryEnqueue(() =>
        {
            ApplyColumnVisibility();
            ApplyGameMode();
            if (!IsLoaded) return;
            Reload();
            ApplyManageLayout(animate: false);
        });

        // The row width is set explicitly from the panel so the star-sized Grid
        // columns always fill it completely, regardless of content.
        ManagePanel.SizeChanged += (_, _) =>
        {
            if (ManagePanel.ActualWidth > 0)
            {
                StopManageWidthTimer();
                ApplyManageLayout(animate: false);
            }
        };
    }

    public void ApplyLanguage()
    {
        var s = Strings.I;
        AccountsTitle.Text = s["dash.accounts"];
        ColAccount.Text = s["dash.colAccount"];
        ColStatus.Text = s["dash.colStatus"];
        ColLast.Text = s["dash.colLast"];
        ColData.Text = s["dash.colData"];
        ActionsTitle.Text = s["dash.actions"];
        AddText.Text = s["dash.add"];
        DeleteButton.Tag = s["dash.delete"];
        RefreshButton.Tag = s["dash.refresh"];
        ManageTitle.Text = s["dash.manage"];
        LauncherLabel.Text = s["dash.launch"];
        GameInput.PlaceholderText = s["dash.serverId"];
        PlayerInput.PlaceholderText = s["dash.playerNick"];
        SearchBox.PlaceholderText = s["dash.search"];
        LogoutButton.Content = s["dash.logout"];

        ToolTipService.SetToolTip(RefreshButton, s["dash.refresh"]);
        ToolTipService.SetToolTip(DeleteButton, s["dash.delete"]);
        ToolTipService.SetToolTip(DashboardSettingsButton, s["landing.settings"]);
        ToolTipService.SetToolTip(SearchBox, s["dash.search"]);
        ToolTipService.SetToolTip(AddGameButton, s["dash.addGame"]);
        ToolTipService.SetToolTip(GameRemoveButton, s["dash.gameRemove"]);

        GamesTab.Content = s["dash.tabGames"];
        AccountsTab.Content = s["dash.tabAccounts"];
        GameSearchBox.PlaceholderText = s["dash.gamesSearch"];
        AddGameText.Text = s["dash.addGame"];
        GameAccountsTitle.Text = s["dash.gameAccounts"].ToUpperInvariant();
        GameAddAccountText.Text = s["dash.gameAddAccount"];
        GameRefreshText.Text = s["dash.gameRefresh"];
        GameRemoveText.Text = s["dash.gameRemove"];
        GameConnectText.Text = s["dash.gameConnect"];
        GameConnectHint.Text = s["dash.gameConnectHint"];
        GameAccountsEmpty.Text = s["dash.gameNoAccounts"];

        _addWindow?.ApplyLanguage();
        _addGameWindow?.ApplyLanguage();
        StyleGameTabs();
        if (_openGameId != null) OpenGameDetail(_openGameId);
        UpdateSortIcons();
        Reload();
    }

    /** Closes the Add account window (called when the main window closes). */
    public void CloseDialogs()
    {
        try { _addWindow?.Close(); } catch { }
        try { _addGameWindow?.Close(); } catch { }
        _addWindow = null;
        _addGameWindow = null;
        _dialogOpen = false;
    }

    /* ---------- table ---------- */

    /** Shows or hides the optional columns and keeps the header in sync with rows. */
    void ApplyColumnVisibility()
    {
        ApplyColumn(ColStatusWidth, HeaderStatus, DashboardPrefs.ShowStatus, 16);
        ApplyColumn(ColLastWidth, HeaderLast, DashboardPrefs.ShowLast, 25);
        ApplyColumn(ColDataWidth, HeaderData, DashboardPrefs.ShowData, 25);

        // A hidden column cannot stay the active sort: fall back to the name.
        if (!DashboardPrefs.ShowStatus && _sortColumn == "status") _sortColumn = "name";
        if (!DashboardPrefs.ShowLast && _sortColumn == "last") _sortColumn = "name";
        if (!DashboardPrefs.ShowData && _sortColumn == "data") _sortColumn = "name";
        UpdateSortIcons();
    }

    static void ApplyColumn(ColumnDefinition column, FrameworkElement header, bool visible, double starWidth)
    {
        column.Width = visible
            ? new GridLength(starWidth, GridUnitType.Star)
            : new GridLength(0);
        header.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Reload()
    {
        // Pull the current list and drop selections for deleted accounts.
        List<AccountInfo> accounts;
        try { accounts = Vault.All()?.ToList() ?? new List<AccountInfo>(); }
        catch (Exception ex)
        {
            App.Dump("DashboardLoad", ex);
            accounts = new List<AccountInfo>();
        }

        var alive = accounts.Select(a => a.Id).ToHashSet();
        _selected.RemoveWhere(id => !alive.Contains(id));
        if (_selected.Count != 1)
        {
            if (_manageMode != null) _animateManageCollapse = true;
            _manageMode = null;
        }

        AccountList.Children.Clear();
        AccountsTitle.Text = $"{Strings.I["dash.accounts"]} ({accounts.Count})";

        _view.Clear();
        _view.AddRange(BuildView(accounts));

        if (_view.Count == 0)
        {
            AccountList.Children.Add(new TextBlock
            {
                Text = Strings.I[accounts.Count == 0 ? "dash.empty" : "dash.notFound"],
                Style = (Style)Application.Current.Resources["AppMutedText"],
                Margin = new Thickness(12, 18, 12, 12),
            });
        }
        else
        {
            for (int i = 0; i < _view.Count; i++)
                AccountList.Children.Add(BuildRow(_view[i], i));
        }

        AccountList.Children.Add(BuildSpacer());
        FontScale.Apply(AccountList);
        UpdateControls(accounts);
        ReloadGames();
    }

    /** Favourites always come first; within groups the chosen sort applies. */
    List<AccountInfo> BuildView(List<AccountInfo> all)
    {
        var query = (_query ?? "").Trim();
        var result = new List<AccountInfo>();

        if (!string.IsNullOrEmpty(query))
            all = all.Where(a =>
                (a.Name ?? "").Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();

        result.AddRange(ApplySort(all.Where(a => a.Favorite)));
        result.AddRange(ApplySort(all.Where(a => !a.Favorite)));
        return result;
    }

    IEnumerable<AccountInfo> ApplySort(IEnumerable<AccountInfo> source)
    {
        if (string.IsNullOrEmpty(_sortColumn)) return source;

        return _sortColumn switch
        {
            "name" => _sortDesc
                ? source.OrderByDescending(a => a.Name ?? "", StringComparer.CurrentCultureIgnoreCase)
                : source.OrderBy(a => a.Name ?? "", StringComparer.CurrentCultureIgnoreCase),
            "status" => _sortDesc
                ? source.OrderByDescending(a => a.Online).ThenBy(a => a.Name ?? "")
                : source.OrderBy(a => a.Online).ThenBy(a => a.Name ?? ""),
            "last" => _sortDesc
                ? source.OrderByDescending(LastOnlineKey).ThenBy(a => a.Name ?? "")
                : source.OrderBy(LastOnlineKey).ThenBy(a => a.Name ?? ""),
            "data" => _sortDesc
                ? source.OrderByDescending(a => a.DataOk).ThenBy(a => a.Name ?? "")
                : source.OrderBy(a => a.DataOk).ThenBy(a => a.Name ?? ""),
            _ => source,
        };
    }

    static DateTime LastOnlineKey(AccountInfo account) =>
        DateTime.TryParseExact(account.LastOnline ?? "", "dd.MM.yyyy HH:mm",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var value)
            ? value
            : DateTime.MinValue;

    /* ---------- search and sorting ---------- */

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _query = SearchBox.Text ?? "";
        Reload();
    }

    void OnSortName(object sender, TappedRoutedEventArgs e) { e.Handled = true; SetSort("name"); }
    void OnSortStatus(object sender, TappedRoutedEventArgs e) { e.Handled = true; SetSort("status"); }
    void OnSortLast(object sender, TappedRoutedEventArgs e) { e.Handled = true; SetSort("last"); }
    void OnSortData(object sender, TappedRoutedEventArgs e) { e.Handled = true; SetSort("data"); }

    void SetSort(string column)
    {
        if (_sortColumn == column)
        {
            _sortDesc = !_sortDesc;
        }
        else
        {
            _sortColumn = column;
            // For status, date and data, "online/newest/current first" is more useful.
            _sortDesc = column is "status" or "last" or "data";
        }
        UpdateSortIcons();
        Reload();
    }

    void UpdateSortIcons()
    {
        var icons = new (string Column, FontIcon Icon)[]
        {
            ("name", SortNameIcon),
            ("status", SortStatusIcon),
            ("last", SortLastIcon),
            ("data", SortDataIcon),
        };
        foreach (var (column, icon) in icons)
        {
            if (icon == null) continue;
            bool active = _sortColumn == column;
            icon.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (active) icon.Glyph = _sortDesc ? "\uE70D" : "\uE70E";
        }
    }

    static FrameworkElement BuildSpacer() => new Border { Height = 8 };

    FrameworkElement BuildRow(AccountInfo account, int index)
    {
        bool selected = _selected.Contains(account.Id);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = DashboardPrefs.ShowStatus ? new GridLength(16, GridUnitType.Star) : new GridLength(0),
        });
        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = DashboardPrefs.ShowLast ? new GridLength(25, GridUnitType.Star) : new GridLength(0),
        });
        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = DashboardPrefs.ShowData ? new GridLength(25, GridUnitType.Star) : new GridLength(0),
        });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });

        // Checkbox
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
        Grid.SetColumn(box, 0);
        grid.Children.Add(box);

        var name = new TextBlock
        {
            Text = string.IsNullOrEmpty(account.Name) ? "—" : account.Name,
            Foreground = TextBrush,
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 10, 0),
        };
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);

        if (DashboardPrefs.ShowStatus)
        {
            var status = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
            };
            status.Children.Add(new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = (Brush)Application.Current.Resources[account.Online ? "AppSuccess" : "AppMuted"],
                VerticalAlignment = VerticalAlignment.Center,
            });
            status.Children.Add(new TextBlock
            {
                Text = Strings.I[account.Online ? "dash.online" : "dash.offline"],
                Foreground = TextBrush,
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center,
            });
            Grid.SetColumn(status, 2);
            grid.Children.Add(status);
        }

        if (DashboardPrefs.ShowLast)
        {
            var last = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(account.LastOnline) ? "—" : account.LastOnline,
                Foreground = MutedBrush,
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 10, 0),
            };
            Grid.SetColumn(last, 3);
            grid.Children.Add(last);
        }

        if (DashboardPrefs.ShowData)
        {
            var data = new TextBlock
            {
                Text = Strings.I[account.DataOk ? "dash.dataOk" : "dash.dataOld"],
                Foreground = (Brush)Application.Current.Resources[account.DataOk ? "AppSuccess" : "AppWarning"],
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            Grid.SetColumn(data, 4);
            grid.Children.Add(data);
        }

        // Favourite: star in the last column.
        var star = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Colors.Transparent),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new FontIcon
            {
                Glyph = account.Favorite ? "\uE735" : "\uE734",
                FontSize = 16,
                Foreground = account.Favorite ? FavoriteGold : MutedBrush,
            },
        };
        ToolTipService.SetToolTip(star, Strings.I[account.Favorite ? "dash.unfavorite" : "dash.favorite"]);
        star.Tapped += (s, e) =>
        {
            e.Handled = true;
            account.Favorite = !account.Favorite;
            Vault.Save();
            Reload();
        };
        Grid.SetColumn(star, 5);
        grid.Children.Add(star);

        var row = new Border
        {
            Padding = new Thickness(12, 13, 10, 13),
            BorderBrush = RowDivider,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Background = selected ? SelectionBrush()
                : account.Favorite ? FavoriteBrush()
                : new SolidColorBrush(Colors.Transparent),
            Child = grid,
            Tag = account.Id,
        };
        row.Tapped += (s, e) =>
        {
            // A row click must not reach the panel; otherwise the empty-area
            // handler would clear the selection immediately.
            e.Handled = true;
            OnRowTapped(account.Id, index);
        };
        row.PointerEntered += (s, e) => { if (!_selected.Contains(account.Id)) row.Background = RowHover; };
        row.PointerExited += (s, e) =>
        {
            if (_selected.Contains(account.Id)) return;
            row.Background = account.Favorite ? FavoriteBrush() : new SolidColorBrush(Colors.Transparent);
        };
        return row;
    }

    static readonly SolidColorBrush FavoriteGold = new(Color.FromArgb(0xFF, 0xE8, 0xC4, 0x6A));

    /** A light golden wave for favourite accounts. */
    static LinearGradientBrush FavoriteBrush() => WaveBrush(Color.FromArgb(0x2E, 0xE0, 0xBA, 0x5E));

    static LinearGradientBrush SelectionBrush()
    {
        var accent = AccentColor;
        return WaveBrush(Color.FromArgb(0x33, accent.R, accent.G, accent.B));
    }

    /**
     * Horizontal wave with transparent edges, like the 2.1.0 selection.
     * The caller sets the colour: blue for selection, white/grey for hover.
     */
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

    /** Clicking an empty spot in the account panel clears the selection. */
    void OnAccountsPanelTapped(object sender, TappedRoutedEventArgs e)
    {
        if (_selected.Count == 0) return;

        _selected.Clear();
        _lastIndex = -1;

        // An expanded drawer collapses with the selection, smoothly.
        if (_manageMode != null)
        {
            _manageMode = null;
            _animateManageCollapse = true;
        }

        UpdateStatusText();
        Reload();
    }

    void OnRowTapped(long id, int index)
    {        bool additive = IsCtrlDown();
        bool range = IsShiftDown();

        if (additive)
        {
            if (!_selected.Remove(id)) _selected.Add(id);
            _lastIndex = index;
        }
        else if (range && _lastIndex >= 0)
        {
            int start = Math.Min(_lastIndex, index);
            int end = Math.Max(_lastIndex, index);
            _selected.Clear();
            for (int i = start; i <= end && i < _view.Count; i++) _selected.Add(_view[i].Id);
        }
        else if (_selected.Count == 1 && _selected.Contains(id))
        {
            _selected.Clear();
            _lastIndex = -1;
        }
        else
        {
            _selected.Clear();
            _selected.Add(id);
            _lastIndex = index;
        }

        if (_selected.Count != 1)
        {
            // Any selection reset (checkbox, Ctrl+click, empty-area click)
            // collapses the expanded drawer smoothly instead of snapping.
            if (_manageMode != null) _animateManageCollapse = true;
            _manageMode = null;
        }
        UpdateStatusText();
        Reload();
    }

    static bool IsCtrlDown() =>
        (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control) &
         Windows.UI.Core.CoreVirtualKeyStates.Down) == Windows.UI.Core.CoreVirtualKeyStates.Down;

    static bool IsShiftDown() =>
        (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift) &
         Windows.UI.Core.CoreVirtualKeyStates.Down) == Windows.UI.Core.CoreVirtualKeyStates.Down;

    void UpdateStatusText()
    {
        if (_selected.Count == 0)
        {
            CoreHost.PushStatus(Strings.I["dash.ready"], "idle");
            return;
        }
        if (_selected.Count == 1)
        {
            var acc = Vault.Find(_selected.First());
            CoreHost.PushStatus(Strings.I.F("dash.selectedOne", acc?.Name ?? "—"), "idle");
            return;
        }
        CoreHost.PushStatus(Strings.I.F("dash.selectedMany", _selected.Count), "idle");
    }

    static readonly SolidColorBrush ManageTitleActive = new(Color.FromArgb(0xFF, 0x88, 0x88, 0x88));
    static readonly SolidColorBrush ManageTitleDisabled = new(Color.FromArgb(0xFF, 0x55, 0x55, 0x55));
    static readonly SolidColorBrush SegmentBg = new(Color.FromArgb(0x8C, 0x1A, 0x1C, 0x24));
    static readonly SolidColorBrush SegmentBorder = new(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush SegmentBgActive = new(Color.FromArgb(0xB3, 0x0F, 0x11, 0x18));
    /** The active drawer border also follows the accent. */
    static SolidColorBrush SegmentBorderActive => new(AccentColor);

    /* ---------- responsive grid (like the 2.1.0 media queries) ---------- */

    void ApplyResponsiveLayout()
    {
        double w = ActualWidth;
        if (w >= 1100)
        {
            DashBody.Padding = new Thickness(28, 24, 28, 24);
            DashBody.ColumnSpacing = 20;
            DashHeader.Padding = new Thickness(28, 16, 28, 16);
            ColSidebar.Width = new GridLength(360);
            Sidebar.SetValue(Grid.RowProperty, 0);
            Sidebar.SetValue(Grid.ColumnProperty, 1);
            RowAccounts.Height = new GridLength(1, GridUnitType.Star);
            RowSidebar.Height = GridLength.Auto;
            AccountsPanel.Height = double.NaN;
        }
        else if (w >= 900)
        {
            DashBody.Padding = new Thickness(20, 20, 20, 20);
            DashBody.ColumnSpacing = 16;
            DashHeader.Padding = new Thickness(20, 13, 20, 13);
            // Wider than the previous 280 px: an expanded drawer must fit the input field.
            ColSidebar.Width = new GridLength(340);
            Sidebar.SetValue(Grid.RowProperty, 0);
            Sidebar.SetValue(Grid.ColumnProperty, 1);
            RowAccounts.Height = new GridLength(1, GridUnitType.Star);
            RowSidebar.Height = GridLength.Auto;
            AccountsPanel.Height = double.NaN;
        }
        else
        {
            DashBody.Padding = new Thickness(18, 18, 18, 18);
            DashBody.ColumnSpacing = 0;
            DashHeader.Padding = new Thickness(14, 10, 14, 10);
            ColSidebar.Width = new GridLength(0);
            Sidebar.SetValue(Grid.RowProperty, 1);
            Sidebar.SetValue(Grid.ColumnProperty, 0);
            RowAccounts.Height = GridLength.Auto;
            RowSidebar.Height = GridLength.Auto;
            AccountsPanel.Height = Math.Clamp(ActualHeight * 0.52, 280, 560);
        }
    }

    void UpdateControls(List<AccountInfo> accounts)
    {
        RefreshButton.IsEnabled = _selected.Count == 1;
        DeleteButton.IsEnabled = _selected.Count > 0;

        bool canManage = _selected.Count == 1;
        if (!canManage) _manageMode = null;

        // Changing the selection in the list must not animate drawer widths;
        // animate only on an explicit segment click or when clearing the
        // selection (empty-area click, checkbox, Ctrl+click).
        bool animate = _animateManageCollapse && !canManage;
        _animateManageCollapse = false;

        // The legacy version dimmed only the panel's children, not the panel itself.
        FadeTo(ManageInner, canManage ? 1 : 0.4, 300, animate);
        ManageInner.IsHitTestVisible = canManage;
        ManageTitle.Foreground = canManage ? ManageTitleActive : ManageTitleDisabled;
        if (!canManage) ClearManageInputs();

        ApplyManageLayout(animate: animate);
    }

    void ApplyManageLayout(bool animate = true)
    {
        bool game = _manageMode == "game";
        bool player = _manageMode == "player";
        bool launcher = _manageMode == "launcher";

        double rowWidth = ManagePanel.ActualWidth - ManagePanel.Padding.Left - ManagePanel.Padding.Right;
        if (rowWidth > 0 && (double.IsNaN(ManageRow.Width) || Math.Abs(ManageRow.Width - rowWidth) > 0.5))
            ManageRow.Width = rowWidth;

        // flex: 1 for inactive drawers and flex: 3 for the active one (do.html).
        if (animate) AnimateManageColumns(game, player, launcher);
        else
        {
            StopManageWidthTimer();
            SetManageColumns(game, player, launcher);
        }

        SegmentBgTo(GameSegment, game);
        SegmentBgTo(PlayerSegment, player);
        SegmentBgTo(LauncherSegment, launcher);

        // The icon fades out while the content fades in.
        ApplySegmentState(GameIcon, GameContent, game, animate);
        ApplySegmentState(PlayerIcon, PlayerContent, player, animate);
        ApplySegmentState(LauncherIcon, LauncherContent, launcher, animate);
    }

    static void SegmentBgTo(Border segment, bool active)
    {
        segment.Background = active ? SegmentBgActive : SegmentBg;
        segment.BorderBrush = active ? SegmentBorderActive : SegmentBorder;
    }

    static void ApplySegmentState(FrameworkElement icon, FrameworkElement content, bool active, bool animate)
    {
        content.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (active)
        {
            content.Opacity = 0;
            FadeTo(content, 1, 300, animate);
        }
        else
        {
            content.Opacity = 0;
        }

        FadeTo(icon, active ? 0 : 1, 200, animate);
    }

    DispatcherTimer _manageWidthTimer;

    /**
     * Current drawer "flex-grow" values: 1 when collapsed, 3 when expanded.
     * These coefficients are animated, like the CSS flex transition in the demo:
     * the Grid recalculates widths itself, so the reverse animation is a true
     * reversal (active 3->1, others 1->1 but growing by share).
     */
    readonly double[] _manageGrow = { 1, 1, 1 };

    void AnimateManageColumns(bool game, bool player, bool launcher)
    {
        var to = new[] { game ? 3.0 : 1.0, player ? 3.0 : 1.0, launcher ? 3.0 : 1.0 };
        var from = new[] { _manageGrow[0], _manageGrow[1], _manageGrow[2] };

        if (!ManageRow.IsLoaded)
        {
            StopManageWidthTimer();
            SetManageColumns(game, player, launcher);
            return;
        }

        StopManageWidthTimer();
        var started = DateTime.UtcNow;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _manageWidthTimer = timer;
        timer.Tick += (_, _) =>
        {
            double t = Math.Clamp((DateTime.UtcNow - started).TotalMilliseconds / 300.0, 0, 1);
            // cubic-bezier(0.25, 0.8, 0.25, 1) ≈ EaseOutCubic.
            double e = 1 - Math.Pow(1 - t, 3);
            for (int i = 0; i < 3; i++)
                SetManageGrow(i, from[i] + (to[i] - from[i]) * e);

            if (t >= 1)
            {
                StopManageWidthTimer();
                SetManageColumns(game, player, launcher);
            }
        };
        timer.Start();
    }

    void SetManageGrow(int index, double grow)
    {
        _manageGrow[index] = grow;
        var width = new GridLength(grow, GridUnitType.Star);
        switch (index)
        {
            case 0: ManageColGame.Width = width; break;
            case 1: ManageColPlayer.Width = width; break;
            default: ManageColLauncher.Width = width; break;
        }
    }

    void StopManageWidthTimer()
    {
        _manageWidthTimer?.Stop();
        _manageWidthTimer = null;
    }

    void SetManageColumns(bool game, bool player, bool launcher)
    {
        SetManageGrow(0, game ? 3 : 1);
        SetManageGrow(1, player ? 3 : 1);
        SetManageGrow(2, launcher ? 3 : 1);
    }

    static void FadeTo(UIElement element, double to, int milliseconds, bool animate)
    {
        if (!animate)
        {
            element.Opacity = to;
            return;
        }

        var anim = new DoubleAnimation
        {
            To = to,
            Duration = TimeSpan.FromMilliseconds(milliseconds),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(anim, element);
        Storyboard.SetTargetProperty(anim, "Opacity");
        var sb = new Storyboard();
        sb.Children.Add(anim);
        sb.Begin();
    }

    void ClearManageInputs()
    {
        GameInput.Text = "";
        PlayerInput.Text = "";
    }

    /* ---------- actions ---------- */

    void OnGameSegmentTapped(object sender, TappedRoutedEventArgs e) =>
        ToggleManageMode("game");

    void OnPlayerSegmentTapped(object sender, TappedRoutedEventArgs e) =>
        ToggleManageMode("player");

    void OnLauncherSegmentTapped(object sender, TappedRoutedEventArgs e)
    {
        if (_selected.Count != 1 || _manageMode == "launcher") return;
        _manageMode = "launcher";
        ClearManageInputs();
        ApplyManageLayout();
    }

    void OnManageContentTapped(object sender, TappedRoutedEventArgs e) => e.Handled = true;

    void ToggleManageMode(string mode)
    {
        if (_selected.Count != 1 || _manageMode == mode) return;

        _manageMode = mode;
        ClearManageInputs();
        ApplyManageLayout();

        if (mode == "game") FocusManageInput(GameInput, mode);
        else if (mode == "player") FocusManageInput(PlayerInput, mode);
    }

    async void FocusManageInput(TextBox input, string mode)
    {
        // In do.html the focus is set after the expand animation finishes.
        await Task.Delay(320);
        if (_manageMode == mode) input.Focus(FocusState.Programmatic);
    }

    void OnManageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            if (_manageMode == "game" || _manageMode == "player") ExecuteManage(_manageMode);
        }
    }

    void OnGameSubmit(object sender, RoutedEventArgs e) => ExecuteManage("game");
    void OnPlayerSubmit(object sender, RoutedEventArgs e) => ExecuteManage("player");

    void ExecuteManage(string mode)
    {
        if (_selected.Count != 1 || _manageMode != mode) return;
        var input = mode == "player" ? PlayerInput : GameInput;
        var value = (input.Text ?? "").Trim();
        if (value.Length == 0) return;

        var acc = Vault.Find(_selected.First());
        if (acc == null) return;
        input.Text = "";
        _manageMode = null;
        ApplyManageLayout();
        RunManage(mode, value, acc);
    }

    async void RunManage(string mode, string value, AccountInfo acc)
    {
        try
        {
            Status(Strings.I.F(mode == "game" ? "dash.enteringGame" : "dash.joiningPlayer", acc.Name, value), "busy");

            await Task.Run(() =>
            {
                string code = null;
                var m = Regex.Match(value, @"(?:code=|privateServerLinkCode=)([A-Za-z0-9\-_]+)");
                if (m.Success) code = m.Groups[1].Value;

                string pid = null, jobId = null, label = null;

                if (mode == "player")
                {
                    var (uid, err) = Roblox.GetUserId(value);
                    if (uid == 0) { Status(Strings.I["err.unexpected"] + err, "danger"); return; }
                    var (place, job, perr) = Roblox.GetUserPlace(acc.Cookie, uid);
                    if (place == null) { Status(Strings.I.F("dash.noPlayerPlace", value, perr), "danger"); return; }
                    pid = place;
                    jobId = job;
                    label = Roblox.GetPlaceName(pid) ?? ("#" + pid);
                }
                else
                {
                    var pm = Regex.Match(value, @"(?:games/|placeId=|\bplaces/)(\d+)");
                    pid = pm.Success ? pm.Groups[1].Value : (Regex.IsMatch(value, @"^\d+$") ? value : null);
                    if (pid == null) { Status(Strings.I["dash.badGameId"], "danger"); return; }
                    label = Roblox.GetPlaceName(pid) ?? ("#" + pid);
                }

                var delay = Math.Clamp(Vault.Settings.JoinDelayMs, 0, 30000);
                if (delay > 0) Thread.Sleep(delay);

                Roblox.Launch(acc, pid, code, jobId, homeMode: false);
                acc.LastPlaceId = pid;
                acc.LastJobId = jobId;
                acc.LastGameName = label;
                acc.LastOnline = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                Roblox.RegisterLaunch(acc);
                Status(Strings.I.F("dash.launching", acc.Name, label), "success");
            });
        }
        catch (Exception ex)
        {
            Status(Strings.I["dash.launchError"] + ex.Message, "danger");
        }
    }

    void OnLaunch(object sender, RoutedEventArgs e) => LaunchSelected();

    async void LaunchSelected()
    {
        if (_selected.Count != 1) return;
        var acc = Vault.Find(_selected.First());
        if (acc == null) return;

        _manageMode = null;
        ApplyManageLayout();
        try
        {
            Status(Strings.I.F("dash.launchingLauncher", acc.Name), "busy");
            await Task.Run(() =>
            {
                Roblox.Launch(acc, null, null, null, homeMode: true);
                acc.LastOnline = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                Roblox.RegisterLaunch(acc);
            });
            Status(Strings.I.F("dash.launcherStarted", acc.Name), "success");
        }
        catch (Exception ex)
        {
            Status(Strings.I["dash.launchError"] + ex.Message, "danger");
        }
    }

    async void OnRefreshAccount(object sender, RoutedEventArgs e)
    {
        if (_selected.Count != 1) return;
        var acc = Vault.Find(_selected.First());
        if (acc == null) return;

        Status(Strings.I.F("dash.checking", acc.Name), "busy");
        var v = await Task.Run(() => Roblox.ValidateCookie(acc.Cookie));
        acc.DataOk = v.ok;
        acc.LastUpdated = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
        Vault.Save();
        Reload();
        Status(v.ok
            ? Strings.I.F("dash.dataFresh", acc.Name)
            : Strings.I.F("dash.dataExpired", acc.Name),
            v.ok ? "success" : "danger");
    }

    /* ---------- adding an account ---------- */

    void OnAddAccount(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen) return;
        _dialogOpen = true;

        // The add form is a separate window, not a layer over the dashboard.
        var dialog = new AddAccountWindow();
        _addWindow = dialog;
        dialog.BrowserRequested = () =>
        {
            dialog.Close();
            _ = AddViaBrowser();
        };
        dialog.CookieRequested = value =>
        {
            dialog.Close();
            _ = AddByCookie(value);
        };
        dialog.Closed += (_, _) =>
        {
            _addWindow = null;
            _dialogOpen = false;
        };
        dialog.Activate();
    }

    void ShowModal(UIElement content, double width = 380)
    {
        ModalCard.Width = width;
        ModalBody.Children.Clear();
        ModalBody.Children.Add(content);
        ModalOverlay.Visibility = Visibility.Visible;
    }

    void CloseModal()
    {
        ModalOverlay.Visibility = Visibility.Collapsed;
        ModalBody.Children.Clear();
        _dialogOpen = false;
    }

    async Task<AccountInfo> AddViaBrowser()
    {
        try
        {
            Status(Strings.I["add.openingBrowser"], "busy");
            var login = new BrowserLoginWindow();
            var cookie = await login.ShowAsync();
            if (string.IsNullOrEmpty(cookie))
            {
                Status(Strings.I["add.noCookie"], "danger");
                return null;
            }
            return await StoreCookie(cookie);
        }
        catch (Exception ex)
        {
            Status(Strings.I["err.unexpected"] + ex.Message, "danger");
            return null;
        }
    }

    async Task<AccountInfo> AddByCookie(string raw)
    {
        var cookie = (raw ?? "").Trim();
        cookie = Regex.Replace(cookie, @"^(_|\.ROBLOSECURITY=|_ROBLOSECURITY=)", "", RegexOptions.IgnoreCase).Trim();
        if (cookie.Length < 50)
        {
            Status(Strings.I["add.badCookie"], "danger");
            return null;
        }
        return await StoreCookie(cookie);
    }

    async Task<AccountInfo> StoreCookie(string cookie)
    {
        var v = await Task.Run(() => Roblox.ValidateCookie(cookie));
        if (!v.ok)
        {
            Status(Strings.I["add.invalidCookie"] + v.err, "danger");
            return null;
        }

        var account = new AccountInfo
        {
            Name = v.name,
            UserId = v.uid,
            Cookie = cookie,
            DataOk = true,
            LastUpdated = DateTime.Now.ToString("dd.MM.yyyy HH:mm"),
        };
        Vault.Upsert(account);
        Vault.Save();
        Reload();
        Status(Strings.I.F("add.added", v.name), "success");
        return account;
    }

    /* ---------- deletion ---------- */

    async void OnDeleteAccounts(object sender, RoutedEventArgs e)
    {
        if (_selected.Count == 0 || _dialogOpen) return;
        _dialogOpen = true;

        var ids = _selected.ToArray();
        try
        {
            var names = ids.Select(id => Vault.Find(id)?.Name ?? "—").ToList();
            var dialog = new DeleteAccountWindow(names);
            if (!await dialog.ShowAsync()) return;

            Vault.Remove(ids);
            Vault.Save();
            _selected.Clear();
            _manageMode = null;
            Reload();
            Status(Strings.I.F("dash.deleted", ids.Length), "success");
        }
        catch (Exception ex)
        {
            App.Dump("DeleteAccounts", ex);
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    /* ---------- misc ---------- */

    void OnOpenSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    /* ---------- games mode ---------- */

    void OnGamesTab(object sender, RoutedEventArgs e) => ShowGamesPage();
    void OnAccountsTab(object sender, RoutedEventArgs e) => ShowAccountsPage();

    /** Shows or hides the games tabs after the Settings toggle changes. */
    void ApplyGameMode()
    {
        bool enabled = DashboardPrefs.GameMode;
        bool wasEnabled = _gameMode;
        _gameMode = enabled;
        DashTabs.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;

        if (!enabled)
        {
            CloseGameDetail();
            GamesPage.Visibility = Visibility.Collapsed;
            DashBody.Visibility = Visibility.Visible;
            StyleGameTabs();
            ApplyResponsiveLayout();
            return;
        }

        // Enabling the mode opens the games shelf first, as requested.
        if (!wasEnabled) ShowGamesPage();
        else StyleGameTabs();
    }

    void ShowGamesPage()
    {
        DashBody.Visibility = Visibility.Collapsed;
        GamesPage.Visibility = Visibility.Visible;
        CloseGameDetail();
        StyleGameTabs();
        ReloadGames();
        DispatcherQueue.TryEnqueue(() =>
        {
            LayoutGameTiles();
            GamesBar.Attach(GamesScroll);
        });
    }

    void ShowAccountsPage()
    {
        CloseGameDetail();
        GamesPage.Visibility = Visibility.Collapsed;
        DashBody.Visibility = Visibility.Visible;
        StyleGameTabs();
        ApplyResponsiveLayout();
    }

    void StyleGameTabs()
    {
        bool games = GamesPage.Visibility == Visibility.Visible;
        StyleTabButton(GamesTab, games);
        StyleTabButton(AccountsTab, !games);
    }

    static void StyleTabButton(Button button, bool active)
    {
        button.Background = active ? TabActiveBg : null;
        button.Foreground = active ? TabActiveFg : TabIdleFg;
    }

    void OnGameSearchChanged(object sender, TextChangedEventArgs e)
    {
        _gamesQuery = GameSearchBox.Text ?? "";
        ReloadGames();
    }

    void ReloadGames()
    {
        if (!_gameMode) return;

        GamesGrid.Children.Clear();
        GamesGrid.RowDefinitions.Clear();
        _gameTiles.Clear();

        var all = Vault.Games ?? new List<GameEntry>();        var query = (_gamesQuery ?? "").Trim();
        var games = string.IsNullOrEmpty(query)
            ? all
            : all.Where(g =>
                (g.Name ?? "").Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                (g.PlaceId ?? "").Contains(query, StringComparison.Ordinal)).ToList();

        GamesEmptyText.Text = Strings.I[all.Count == 0 ? "dash.gamesEmpty" : "dash.gamesNotFound"];
        GamesEmptyText.Visibility = games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        GamesGrid.Visibility = games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (games.Count == 0) return;

        int rows = (games.Count + 3) / 4;
        for (int i = 0; i < rows; i++)
            GamesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int i = 0; i < games.Count; i++)
        {
            var game = games[i];
            var tile = BuildGameTile(game, Vault.AccountsForGame(game.PlaceId).Count);
            Grid.SetRow(tile, i / 4);
            Grid.SetColumn(tile, i % 4);
            GamesGrid.Children.Add(tile);
            _gameTiles.Add(tile);
        }

        FontScale.Apply(GamesGrid);
        LayoutGameTiles();
        RepairGamesArt(games);
    }

    /** One-shot background repair for slots whose artwork failed earlier. */
    readonly HashSet<string> _artAttempted = new();
    bool _artRepairing;

    void RepairGamesArt(List<GameEntry> games)
    {
        if (_artRepairing) return;

        var missing = games
            .Where(g => !string.IsNullOrEmpty(g.PlaceId) && !_artAttempted.Contains(g.PlaceId))
            .Where(g =>
            {
                var banner = GameCatalog.ArtPath(g.BannerFile);
                var icon = GameCatalog.ArtPath(g.IconFile);
                return (banner == null || !File.Exists(banner)) &&
                       (icon == null || !File.Exists(icon));
            })
            .ToList();
        if (missing.Count == 0) return;

        foreach (var game in missing) _artAttempted.Add(game.PlaceId);
        _artRepairing = true;

        _ = Task.Run(() =>
        {
            bool changed = false;
            foreach (var game in missing)
            {
                try { if (GameCatalog.RefreshArt(game)) changed = true; }
                catch (Exception ex) { CoreHost.Log("game art repair: " + ex.Message); }
            }

            DispatcherQueue.TryEnqueue(() =>
            {
                _artRepairing = false;
                if (!changed) return;
                Vault.Save();
                ReloadGames();
            });
        });
    }

    /** Portrait card: the height is twice the column width, four equal columns. */
    void LayoutGameTiles()
    {
        if (_gameTiles.Count == 0) return;

        // The ScrollViewer knows the usable width even when the inner grid is
        // still being measured, so it is the more reliable source here.
        double width = GamesScroll.ViewportWidth > 0 ? GamesScroll.ViewportWidth : GamesGrid.ActualWidth;
        width -= GamesScroll.Padding.Left + GamesScroll.Padding.Right;
        if (width <= 0) return;

        double tileWidth = Math.Max(120, (width - 3 * 16) / 4);
        double height = Math.Round(tileWidth);

        foreach (var column in GamesGrid.ColumnDefinitions)
            column.Width = new GridLength(tileWidth);

        foreach (var tile in _gameTiles)
        {
            tile.Width = tileWidth;
            tile.Height = height;
        }
    }

    FrameworkElement BuildGameTile(GameEntry game, int accountCount)
    {
        var button = new Button
        {
            Padding = new Thickness(0),
            BorderThickness = new Thickness(1),
            BorderBrush = GameCardBorder,
            CornerRadius = new CornerRadius(14),
            Background = GameCardBg,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        button.Click += (_, _) => OpenGameDetail(game.PlaceId);
        AutomationProperties.SetAutomationId(button, "GameTile_" + game.PlaceId);
        ToolTipService.SetToolTip(button, game.Name);

        var content = new Grid();

        var art = GameCatalog.ArtPath(game.IconFile) ?? GameCatalog.ArtPath(game.BannerFile);
        if (!string.IsNullOrEmpty(art) && File.Exists(art))
        {
            content.Children.Add(new Image
            {
                Source = new BitmapImage(new Uri(art)),
                Stretch = Stretch.UniformToFill,
            });
        }
        else
        {
            content.Children.Add(new FontIcon
            {
                Glyph = "\uE7FC",
                FontSize = 42,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x55, 0x55, 0x55)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }

        var gradient = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.45),
            EndPoint = new Point(0, 1),
        };
        gradient.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0x00, 0, 0, 0), Offset = 0 });
        gradient.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0xF2, 0, 0, 0), Offset = 1 });
        content.Children.Add(new Border { Background = gradient });

        var info = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Padding = new Thickness(16, 0, 16, 16),
            Spacing = 4,
        };
        info.Children.Add(new TextBlock
        {
            Text = game.Name,
            Style = (Style)Application.Current.Resources["AppBody"],
            FontSize = 17,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = TextBrush,
        });
        info.Children.Add(new TextBlock
        {
            Text = Strings.I.F("dash.gameAccountsCount", accountCount),
            Style = (Style)Application.Current.Resources["AppCaption"],
            FontSize = 12.5,
            Foreground = MutedBrush,
        });
        content.Children.Add(info);

        button.Content = content;
        return button;
    }

    void OnAddGame(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen) return;
        _dialogOpen = true;

        var window = new AddGameWindow();
        _addGameWindow = window;
        window.Closed += (_, _) =>
        {
            _addGameWindow = null;
            _dialogOpen = false;
            ReloadGames();
        };
        window.Activate();
    }

    void OpenGameDetail(string placeId)
    {
        var game = Vault.FindGame(placeId);
        if (game == null)
        {
            CloseGameDetail();
            return;
        }

        _openGameId = placeId;
        GameDetailTitle.Text = game.Name;
        GameDetailId.Text = Strings.I.F("dash.gameId", game.PlaceId);
        GamePanelTitle.Text = game.Name;
        GamePanelId.Text = Strings.I.F("dash.gameId", game.PlaceId);

        var icon = GameCatalog.ArtPath(game.IconFile) ?? GameCatalog.ArtPath(game.BannerFile);
        bool hasArt = !string.IsNullOrEmpty(icon) && File.Exists(icon);
        GameIconImage.Source = hasArt ? new BitmapImage(new Uri(icon)) : null;
        GameIconImage.Visibility = hasArt ? Visibility.Visible : Visibility.Collapsed;
        GameIconPlaceholder.Visibility = hasArt ? Visibility.Collapsed : Visibility.Visible;

        var accounts = Vault.AccountsForGame(placeId);
        long selected = SelectedGameAccount(placeId, accounts);
        GameAccountsTitle.Text = Strings.I["dash.gameAccounts"].ToUpperInvariant() +
                                 $" ({accounts.Count})";
        GameAccountsList.Children.Clear();
        foreach (var account in accounts)
            GameAccountsList.Children.Add(BuildGameAccountRow(account, selected, placeId, game));

        GameAccountsEmpty.Visibility = accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        GameConnectButton.IsEnabled = accounts.Count > 0;
        GameConnectHint.Visibility = accounts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        GameDetailPage.Visibility = Visibility.Visible;
        FontScale.Apply(GameDetailPage);
        GameAccountsBar.Attach(GameAccountsScroll);
    }

    void CloseGameDetail()
    {
        _openGameId = null;
        GameDetailPage.Visibility = Visibility.Collapsed;
    }

    void OnCloseGameDetail(object sender, RoutedEventArgs e) => CloseGameDetail();

    long SelectedGameAccount(string placeId, List<AccountInfo> accounts)
    {
        if (_gameSelection.TryGetValue(placeId, out var selected) &&
            accounts.Any(a => a.Id == selected))
            return selected;

        selected = accounts.FirstOrDefault()?.Id ?? 0;
        _gameSelection[placeId] = selected;
        return selected;
    }

    void SelectGameAccount(string placeId, long accountId)
    {
        _gameSelection[placeId] = accountId;
        OpenGameDetail(placeId);
    }

    FrameworkElement BuildGameAccountRow(AccountInfo account, long selected, string placeId, GameEntry game)
    {
        bool active = account.Id == selected;
        var accent = new SolidColorBrush(AccentColor);

        var border = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 10, 10),
            BorderThickness = new Thickness(1),
            BorderBrush = active ? accent : SubtleBrush,
            Background = new SolidColorBrush(active
                ? Color.FromArgb(0x26, AccentColor.R, AccentColor.G, AccentColor.B)
                : Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        border.Tapped += (_, _) => SelectGameAccount(placeId, account.Id);

        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = account.Name,
            Style = (Style)Application.Current.Resources["AppRowTitle"],
        });
        text.Children.Add(new TextBlock
        {
            Text = account.UserId > 0 ? "ID: " + account.UserId : "",
            Style = (Style)Application.Current.Resources["AppCaption"],
            Foreground = MutedBrush,
        });
        grid.Children.Add(text);

        // The tag is what binds this account to the game slot.
        var chip = new Border
        {
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(8, 3, 10, 3),
            Background = new SolidColorBrush(Color.FromArgb(0x24, AccentColor.R, AccentColor.G, AccentColor.B)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var chipContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        chipContent.Children.Add(new FontIcon
        {
            Glyph = "\uE8EC",
            FontSize = 10,
            Foreground = accent,
        });
        chipContent.Children.Add(new TextBlock
        {
            Text = game.Name,
            FontSize = 11,
            Foreground = accent,
            MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 180,
            VerticalAlignment = VerticalAlignment.Center,
        });
        chip.Child = chipContent;
        Grid.SetColumn(chip, 1);
        grid.Children.Add(chip);

        var check = new FontIcon
        {
            Glyph = "\uE73E",
            FontSize = 14,
            Foreground = accent,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = active ? Visibility.Visible : Visibility.Collapsed,
        };
        Grid.SetColumn(check, 2);
        grid.Children.Add(check);

        var unbind = new Button
        {
            Style = (Style)Application.Current.Resources["AppOverlayButton"],
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTipService.SetToolTip(unbind, Strings.I["dash.gameUnbind"]);
        unbind.Content = new FontIcon { Glyph = "\uE711", FontSize = 12 };
        unbind.Click += (_, _) =>
        {
            Vault.UntagAccount(account.Id, placeId);
            OpenGameDetail(placeId);
            ReloadGames();
        };
        Grid.SetColumn(unbind, 3);
        grid.Children.Add(unbind);

        border.Child = grid;
        return border;
    }

    void OnGameAddAccount(object sender, RoutedEventArgs e)
    {
        if (_openGameId == null) return;
        var game = Vault.FindGame(_openGameId);
        if (game == null) return;

        var tagged = Vault.AccountsForGame(game.PlaceId).Select(a => a.Id).ToHashSet();
        var available = Vault.All().Where(a => !tagged.Contains(a.Id)).ToList();

        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock
        {
            Text = Strings.I["dash.gamePickerTitle"],
            Style = (Style)Application.Current.Resources["AppPanelTitle"],
            Margin = new Thickness(0, 0, 0, 6),
        });

        var list = new StackPanel { Spacing = 6 };
        if (available.Count == 0)
        {
            list.Children.Add(new TextBlock
            {
                Text = Strings.I["dash.gameNoExisting"],
                Style = (Style)Application.Current.Resources["AppMutedText"],
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4),
            });
        }

        foreach (var item in available)
        {
            var account = item;
            var choose = new Button
            {
                Content = account.Name,
                Style = (Style)Application.Current.Resources["AppSecondaryButton"],
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 2),
            };
            choose.Click += (_, _) =>
            {
                CloseModal();
                if (Vault.TagAccount(account.Id, game.PlaceId))
                {
                    Status(Strings.I.F("dash.gameTagged", account.Name), "success");
                    OpenGameDetail(game.PlaceId);
                    ReloadGames();
                }
            };
            list.Children.Add(choose);
        }

        panel.Children.Add(new ScrollViewer
        {
            Content = list,
            MaxHeight = 360,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });

        var addNew = new Button
        {
            Content = Strings.I["dash.gameNewAccount"],
            Style = (Style)Application.Current.Resources["AppPrimaryButton"],
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 8, 0, 0),
        };
        addNew.Click += async (_, _) =>
        {
            CloseModal();
            var account = await AddAccountInteractiveAsync();
            if (account == null) return;
            Vault.TagAccount(account.Id, game.PlaceId);
            Status(Strings.I.F("dash.gameTagged", account.Name), "success");
            OpenGameDetail(game.PlaceId);
            ReloadGames();
        };
        panel.Children.Add(addNew);

        ShowModal(panel, 420);
    }

    async void OnGameConnect(object sender, RoutedEventArgs e)
    {
        var game = _openGameId == null ? null : Vault.FindGame(_openGameId);
        if (game == null) return;

        var accounts = Vault.AccountsForGame(game.PlaceId);
        long selected = SelectedGameAccount(game.PlaceId, accounts);
        var account = accounts.FirstOrDefault(a => a.Id == selected) ?? accounts.FirstOrDefault();
        if (account == null)
        {
            Status(Strings.I["dash.gameNeedAccount"], "danger");
            return;
        }

        try
        {
            Status(Strings.I.F("dash.enteringGame", account.Name, game.Name), "busy");
            await Task.Run(() =>
            {
                var delay = Math.Clamp(Vault.Settings.JoinDelayMs, 0, 30000);
                if (delay > 0) Thread.Sleep(delay);

                Roblox.Launch(account, game.PlaceId, null, null, homeMode: false);
                account.LastPlaceId = game.PlaceId;
                account.LastJobId = null;
                account.LastGameName = game.Name;
                account.LastOnline = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                Roblox.RegisterLaunch(account);
            });
            Status(Strings.I.F("dash.launching", account.Name, game.Name), "success");
            Reload();
        }
        catch (Exception ex)
        {
            Status(Strings.I["dash.launchError"] + ex.Message, "danger");
        }
    }

    async void OnRefreshGame(object sender, RoutedEventArgs e)
    {
        var game = _openGameId == null ? null : Vault.FindGame(_openGameId);
        if (game == null) return;

        GameRefreshButton.IsEnabled = false;
        Status(Strings.I["dash.gameRefreshing"], "busy");
        try
        {
            bool ok = await Task.Run(() => GameCatalog.Refresh(game));
            if (ok)
            {
                Vault.Save();
                OpenGameDetail(game.PlaceId);
                ReloadGames();
                Status(Strings.I["dash.gameRefreshed"], "success");
            }
            else
            {
                Status(Strings.I["dash.gameRefreshFailed"], "danger");
            }
        }
        catch (Exception ex)
        {
            Status(Strings.I["dash.gameRefreshFailed"] + " " + ex.Message, "danger");
        }
        finally
        {
            GameRefreshButton.IsEnabled = true;
        }
    }

    void OnRemoveGame(object sender, RoutedEventArgs e)
    {
        var game = _openGameId == null ? null : Vault.FindGame(_openGameId);
        if (game == null) return;

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock
        {
            Text = Strings.I["dash.gameDeleteHeading"],
            Style = (Style)Application.Current.Resources["AppPanelTitle"],
        });
        panel.Children.Add(new TextBlock
        {
            Text = Strings.I.F("dash.gameDeleteBody", game.Name),
            Style = (Style)Application.Current.Resources["AppMutedText"],
            TextWrapping = TextWrapping.Wrap,
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var remove = new Button
        {
            Content = Strings.I["dash.gameRemove"],
            Style = (Style)Application.Current.Resources["AppPrimaryButton"],
            Padding = new Thickness(14, 8, 14, 8),
        };
        remove.Click += (_, _) =>
        {
            CloseModal();
            string placeId = game.PlaceId;
            Vault.RemoveGame(placeId);
            CloseGameDetail();
            ReloadGames();
            Status(Strings.I["dash.gameRemoved"], "success");
        };
        var cancel = new Button
        {
            Content = Strings.I["common.cancel"],
            Style = (Style)Application.Current.Resources["AppSecondaryButton"],
            Padding = new Thickness(14, 8, 14, 8),
        };
        cancel.Click += (_, _) => CloseModal();
        buttons.Children.Add(remove);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);

        ShowModal(panel, 380);
    }

    /** The ordinary add-account window, awaiting the account it creates. */
    async Task<AccountInfo> AddAccountInteractiveAsync()
    {
        if (_dialogOpen) return null;
        _dialogOpen = true;

        var completion = new TaskCompletionSource<AccountInfo>();
        var dialog = new AddAccountWindow();
        _addWindow = dialog;
        bool handled = false;

        dialog.BrowserRequested = async () =>
        {
            handled = true;
            dialog.Close();
            try { completion.TrySetResult(await AddViaBrowser()); }
            catch { completion.TrySetResult(null); }
        };
        dialog.CookieRequested = async value =>
        {
            handled = true;
            dialog.Close();
            try { completion.TrySetResult(await AddByCookie(value)); }
            catch { completion.TrySetResult(null); }
        };
        dialog.Closed += (_, _) =>
        {
            _addWindow = null;
            _dialogOpen = false;
            if (!handled) completion.TrySetResult(null);
        };
        dialog.Activate();

        return await completion.Task;
    }

    void OnLogout(object sender, RoutedEventArgs e) => LogoutRequested?.Invoke();

    static void Status(string text, string kind) => CoreHost.PushStatus(text, kind);
}
