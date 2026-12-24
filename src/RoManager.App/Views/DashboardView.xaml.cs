using System.Text.RegularExpressions;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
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
    /** Header anchor used by the main window to keep notifications clear of the settings button. */
    public FrameworkElement SettingsAnchor => DashboardSettingsButton;

    readonly HashSet<long> _selected = new();
    int _lastIndex = -1;
    string _manageMode; // game | player
    bool _dialogOpen;
    bool _animateManageCollapse;
    AddAccountWindow _addWindow;
    AddGameWindow _addGameWindow;

    /** game placeId -> open slot, plus the shelf search and mass-selection state. */
    readonly HashSet<string> _gameSelected = new();
    readonly List<FrameworkElement> _gameTiles = new();
    string _gamesQuery = "";
    string _openGameId;
    bool _gameMode;
    bool _gamesSelectMode;

    /** Bound-account table inside a slot: its own selection, search and sorting. */
    readonly HashSet<long> _gameAccountSelected = new();
    readonly List<AccountInfo> _gameView = new();
    string _gameAccountQuery = "";
    string _gameSortColumn = "";
    bool _gameSortDesc;
    int _gameLastIndex = -1;

    /** Accounts in the current display order (search, favourites, sorting). */
    readonly List<AccountInfo> _view = new();
    string _query = "";
    string _sortColumn = "";
    bool _sortDesc;
    /** Place ids selected in the tag filter; empty means no filter. */
    readonly HashSet<string> _tagFilter = new();
    /** Labels selected in the filter card; empty means no filter. */
    readonly HashSet<string> _labelFilter = new();
    Button _tagFilterClearButton;
    Popup _tagFilterPopup;
    long _tagFilterClosedAt;
    /** Row grids kept in sync while a column grip is dragged. */
    readonly List<Grid> _rowGrids = new();
    /** The name column never shrinks below this, so the table cannot collapse. */
    const double MinNameWidth = 130;
    bool _sanitizingWidths;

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
        // The accounts table has a fixed format: checkbox, avatar, username,
        // favourite. The optional ids stay in the canonical order so the star
        // keeps its physical column at the far right.
        _order = DashboardPrefs.OrderIds.ToList();
        ApplyColumnOrder();
        ApplyColumnVisibility();
        ApplyLanguage();
        ApplyGameMode();
        Loaded += (_, _) =>
        {
            ApplyResponsiveLayout();
            AccountsBar.Attach(AccountsScroll);
            GamesBar.Attach(GamesScroll);
            GameTableBar.Attach(GameTableScroll);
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
        ToolTipService.SetToolTip(HeaderLabels, s["dash.labels"]);
        ToolTipService.SetToolTip(HeaderStatus, s["dash.colStatus"]);
        ToolTipService.SetToolTip(HeaderActivity, s["dash.colActivity"]);
        ToolTipService.SetToolTip(HeaderLast, s["dash.colLast"]);
        ToolTipService.SetToolTip(HeaderData, s["dash.colData"]);
        ToolTipService.SetToolTip(ColAvatarIcon, s["dash.colAvatar"]);
        ToolTipService.SetToolTip(ColTagsIcon, s["dash.tagsColumn"]);
        ToolTipService.SetToolTip(HeaderName, s["dash.colAccount"]);        ActionsTitle.Text = s["dash.actions"];
        AddText.Text = s["dash.add"];
        DeleteButton.Tag = s["dash.delete"];
        RefreshButton.Tag = s["dash.refresh"];
        ManageTitle.Text = s["dash.manage"];
        DetailsEmptyText.Text = s["dash.selectAccount"];
        DetailsTitle.Text = s["dash.details"];
        LauncherLabel.Text = s["dash.launch"];
        GameInput.PlaceholderText = s["dash.serverId"];
        PlayerInput.PlaceholderText = s["dash.playerNick"];
        SearchBox.PlaceholderText = s["dash.search"];
        LogoutButton.Content = s["dash.logout"];

        ToolTipService.SetToolTip(RefreshButton, s["dash.refresh"] + " (F5)");
        ToolTipService.SetToolTip(DeleteButton, s["dash.delete"] + " (Del)");
        ToolTipService.SetToolTip(DashboardSettingsButton, s["landing.settings"] + " (Ctrl+,)");
        ToolTipService.SetToolTip(SearchBox, s["dash.search"] + " (Ctrl+F)");
        ToolTipService.SetToolTip(AddGameButton, s["dash.addGame"]);
        ToolTipService.SetToolTip(SelectGamesButton, s["dash.gameSelectMode"]);
        ToolTipService.SetToolTip(DeleteSelectedGamesButton, s["dash.gamesDelete"]);
        ToolTipService.SetToolTip(GameRefreshButton, s["dash.gameRefresh"] + " (F5)");
        ToolTipService.SetToolTip(GameUnbindButton, s["dash.gameUnbind"]);
        ToolTipService.SetToolTip(TagFilterButton, s["dash.tagFilter"]);

        GamesTab.Content = s["dash.tabGames"];
        AccountsTab.Content = s["dash.tabAccounts"];
        GameSearchBox.PlaceholderText = s["dash.gamesSearch"];
        ToolTipService.SetToolTip(GameSearchBox, s["dash.gamesSearch"] + " (Ctrl+F)");
        AddGameText.Text = s["dash.addGame"];
        GameAddAccountText.Text = s["dash.add"];
        ToolTipService.SetToolTip(GameAddAccountButton, s["dash.gameAddAccount"]);
        GameActionsTitle.Text = s["dash.actions"];
        GameDetailsTitle.Text = s["dash.details"];
        GameDetailsEmptyText.Text = s["dash.selectAccount"];
        ToolTipService.SetToolTip(GameConnectButton, s["dash.gameConnect"]);
        GameAccountsEmpty.Text = s["dash.gameNoAccounts"];
        GameAccountSearchBox.PlaceholderText = s["dash.gameAccountsSearch"];
        ToolTipService.SetToolTip(GameAccountSearchBox, s["dash.gameAccountsSearch"] + " (Ctrl+F)");
        ToolTipService.SetToolTip(GameHeaderName, s["dash.colAccount"]);
        ToolTipService.SetToolTip(GameHeaderStatus, s["dash.colStatus"]);        ToolTipService.SetToolTip(GameHeaderLast, s["dash.colLast"]);
        ToolTipService.SetToolTip(GameHeaderData, s["dash.colData"]);
        ToolTipService.SetToolTip(GameColAvatar, s["dash.colAvatar"]);
        ToolTipService.SetToolTip(GameColTag, s["dash.gameTagColumn"]);
        GamePrivateTitle.Text = s["dash.gamePrivateTitle"];
        GamePrivateLinkBox.PlaceholderText = s["dash.gamePrivatePlaceholder"];
        ToolTipService.SetToolTip(GamePrivateInfo, s["dash.gamePrivateHint"]);
        ToolTipService.SetToolTip(GamePrivateTitle, s["dash.gamePrivateHint"]);
        ToolTipService.SetToolTip(GamePrivateJoinButton, s["dash.gamePrivateJoin"]);
        GamePrivateEditButton.Tag = s["dash.gamePrivateEdit"];
        UpdatePrivateLinkUi();
        ApplyGameColumnVisibility();
        UpdateGameSelectionUi();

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

    /** Fixed table format: checkbox, avatar, username, favourite star. */
    void ApplyColumnVisibility()
    {
        ApplyFixedColumn(ColAvatarWidth, ColAvatarIcon, true, 40);
        ColAvatarIcon.Visibility = Visibility.Visible;
        ColNameWidth.MinWidth = MinNameWidth;
        ColNameWidth.Width = new GridLength(1, GridUnitType.Star);

        HeaderName.Visibility = Visibility.Visible;
        HeaderStar.Visibility = Visibility.Visible;
        foreach (var id in _order)
            if (id != "star")
                HeaderOf(id).Visibility = Visibility.Collapsed;

        UpdateSortIcons();
        ApplyWidths(CurrentWidths());
    }

    /* ---------- optional column order ---------- */

    /** Optional column ids in their current left-to-right order. */
    List<string> _order = new();

    int SlotOf(string id)
    {
        int slot = _order.IndexOf(id);
        return slot >= 0 ? slot : 0;
    }

    string IdAt(int slot) =>
        slot >= 0 && slot < _order.Count ? _order[slot] : DashboardPrefs.ColumnIds[0];

    FrameworkElement HeaderOf(string id) => id switch
    {
        "labels" => HeaderLabels,
        "status" => HeaderStatus,
        "activity" => HeaderActivity,
        "last" => HeaderLast,
        "data" => HeaderData,
        "star" => HeaderStar,
        _ => HeaderTags,
    };

    /** Favourite column: reorderable, but always 34 px (no resize grip). */
    const double StarWidth = 34;

    static bool VisibleOf(string id) => id switch
    {
        "labels" => true,
        "status" => DashboardPrefs.ShowStatus,
        "activity" => DashboardPrefs.ShowActivity,
        "last" => DashboardPrefs.ShowLast,
        "data" => DashboardPrefs.ShowData,
        "star" => true,
        _ => DashboardPrefs.GameMode,
    };

    static double WidthOf(string id) => id switch
    {
        "labels" => DashboardPrefs.WidthLabels,
        "status" => DashboardPrefs.WidthStatus,
        "activity" => DashboardPrefs.WidthActivity,
        "last" => DashboardPrefs.WidthLast,
        "data" => DashboardPrefs.WidthData,
        "star" => StarWidth,
        _ => DashboardPrefs.WidthTags,
    };

    /** Visible pixel width of an order slot; zero when the column is hidden. */
    static double SlotWidth(string id, double[] widths) =>
        id == "star"
            ? StarWidth
            : VisibleOf(id) ? widths[Array.IndexOf(DashboardPrefs.ColumnIds, id)] : 0;

    /** Places the headers into grid columns 3..9 in the saved order. */
    void ApplyColumnOrder()
    {
        for (int slot = 0; slot < _order.Count; slot++)
            Grid.SetColumn(HeaderOf(_order[slot]), 3 + slot);
    }

    static void ApplyColumn(ColumnDefinition column, FrameworkElement header, bool visible, double starWidth)
    {
        column.Width = visible
            ? new GridLength(starWidth, GridUnitType.Star)
            : new GridLength(0);
        header.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    static void ApplyFixedColumn(ColumnDefinition column, FrameworkElement header, bool visible, double width)
    {
        column.Width = visible ? new GridLength(width) : new GridLength(0);
        header.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    /* ---------- draggable column widths ---------- */

    double[] _dragWidths;
    readonly List<ColumnGrip> _grips = new();
    ColumnGrip _nameGrip;

    static double[] CurrentWidths() => new[]
    {
        DashboardPrefs.WidthLabels,
        DashboardPrefs.WidthStatus,
        DashboardPrefs.WidthActivity,
        DashboardPrefs.WidthLast,
        DashboardPrefs.WidthData,
        DashboardPrefs.WidthTags,
    };

    /**
     * One grip per visible resizable column, on its right edge. The grip sits
     * on the boundary between two columns and moves both of them: the left one
     * grows by exactly what the right one gives up. This is what makes any
     * divider draggable even when a neighbour was stretched very wide.
     */
    void SyncGrips()
    {
        EnsureNameGrip();

        var wanted = new List<string>();
        foreach (var id in _order)
            if (id != "star" && VisibleOf(id)) wanted.Add(id);

        bool same = _grips.Count == wanted.Count;
        for (int i = 0; same && i < wanted.Count; i++)
            same = _grips[i].Tag as string == wanted[i];
        if (same) return;

        foreach (var grip in _grips) AccountsHeaderGrid.Children.Remove(grip);
        _grips.Clear();
        for (int i = 0; i < wanted.Count; i++)
        {
            var id = wanted[i];
            int leftIndex = Array.IndexOf(DashboardPrefs.ColumnIds, id);
            int rightIndex = i + 1 < wanted.Count
                ? Array.IndexOf(DashboardPrefs.ColumnIds, wanted[i + 1])
                : -1;
            AttachGrip(HeaderOf(id), 3 + SlotOf(id), leftIndex, id, rightIndex);
        }
    }

    void AttachGrip(FrameworkElement header, int column, int leftIndex, string id,
        int rightIndex)
    {
        var grip = new ColumnGrip
        {
            // A wide invisible hit area centred on the divider. The grip owns
            // the right edge of its column, so it resizes the pair on both
            // sides of that edge.
            Width = 14,
            Margin = new Thickness(0, 0, -7, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Tag = id,
        };
        Grid.SetColumn(grip, column);
        grip.Dragged += delta => ResizeColumns(leftIndex, rightIndex, delta);
        grip.DragFinished += () =>
        {
            if (_dragWidths == null) return;
            var w = _dragWidths;
            DashboardPrefs.SaveWidths(w[0], w[1], w[2], w[3], w[4], w[5]);
            _dragWidths = null;
            ApplyColumnVisibility();
        };
        _grips.Add(grip);
        AccountsHeaderGrid.Children.Add(grip);
    }

    /**
     * The account (name) column is the flexible one: it takes whatever space
     * the fixed columns leave. Its divider therefore resizes the column on the
     * right and the name follows automatically, so the table still fills the
     * card and the divider always tracks the pointer.
     */
    void EnsureNameGrip()
    {
        if (_nameGrip != null) return;

        var grip = new ColumnGrip
        {
            Width = 14,
            Margin = new Thickness(0, 0, -7, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Tag = "name",
        };
        Grid.SetColumn(grip, 2);
        grip.Dragged += ResizeNameBoundary;
        grip.DragFinished += () =>
        {
            if (_dragWidths == null) return;
            var w = _dragWidths;
            DashboardPrefs.SaveWidths(w[0], w[1], w[2], w[3], w[4], w[5]);
            _dragWidths = null;
            ApplyColumnVisibility();
        };
        _nameGrip = grip;
        AccountsHeaderGrid.Children.Add(grip);
    }

    /** Index into ColumnIds of the first visible resizable column after the name. */
    int FirstResizableWidthIndex()
    {
        foreach (var id in _order)
            if (id != "star" && VisibleOf(id))
                return Array.IndexOf(DashboardPrefs.ColumnIds, id);
        return -1;
    }

    /**
     * Drags the divider right of the name column. A right drag grows the name
     * by shrinking the first fixed column, a left drag does the opposite; the
     * name never goes below MinNameWidth and the neighbour never below its own
     * minimum.
     */
    void ResizeNameBoundary(double delta)
    {
        _dragWidths ??= DisplayedWidths();
        var widths = _dragWidths;
        int right = FirstResizableWidthIndex();
        if (right < 0) return;

        double min = DashboardPrefs.MinColumnWidth;
        double nameWidth = ColNameWidth.ActualWidth;
        // Moving right (positive delta) must grow the name, so the fixed
        // column gives the same amount up.
        double change = -delta;
        double maxGrow = Math.Max(0, nameWidth - MinNameWidth);
        double maxShrink = Math.Max(0, widths[right] - min);
        change = Math.Clamp(change, -maxGrow, maxShrink);

        widths[right] = Math.Max(min, widths[right] + change);
        ApplyWidths(widths);
    }

    /** Current on-screen widths, so a drag never jumps when the layout was squeezed. */
    double[] DisplayedWidths()
    {
        var widths = CurrentWidths();
        for (int i = 0; i < DashboardPrefs.ColumnIds.Length; i++)
        {
            var id = DashboardPrefs.ColumnIds[i];
            if (!VisibleOf(id)) continue;
            int slot = SlotOf(id);
            double actual = AccountsHeaderGrid.ColumnDefinitions[3 + slot].ActualWidth;
            if (actual > 0) widths[i] = actual;
        }
        return widths;
    }

    /**
     * Moves the divider between two columns: the left one grows by the same
     * amount the right one gives up (and the other way around when dragged
     * left). The sum stays constant, so no column can lock its neighbour.
     */
    void ResizeColumns(int leftIndex, int rightIndex, double delta)
    {
        _dragWidths ??= DisplayedWidths();
        var widths = _dragWidths;
        double min = DashboardPrefs.MinColumnWidth;

        if (rightIndex >= 0)
        {
            double maxGrow = Math.Max(0, widths[rightIndex] - min);
            double maxShrink = Math.Max(0, widths[leftIndex] - min);
            double actual = Math.Clamp(delta, -maxShrink, maxGrow);
            widths[leftIndex] += actual;
            widths[rightIndex] -= actual;
        }
        else
        {
            // The last data column only has the fixed star to its right, so
            // the flexible name column sets the limit for growth.
            double free = 0;
            double space = ColumnSpace();
            if (space > 0)
            {
                var visible = VisibleFlags();
                double total = 0;
                for (int i = 0; i < widths.Length; i++)
                    if (visible[i]) total += widths[i];
                free = Math.Max(0, space - StarWidth - MinNameWidth - total);
            }
            widths[leftIndex] = Math.Max(min,
                widths[leftIndex] + Math.Min(delta, free));
        }
        ApplyWidths(widths);
    }

    /** Width available to the columns right of the checkbox and avatar. */
    double ColumnSpace()
    {
        // The header content box is the exact width the table columns must
        // fill: it already excludes the card insets and the scrollbar strip.
        double rowWidth = AccountsHeaderGrid.ActualWidth -
            AccountsHeaderGrid.Padding.Left - AccountsHeaderGrid.Padding.Right;
        if (rowWidth <= 0)
            rowWidth = AccountsScroll.ActualWidth - AccountsScroll.Padding.Right - 12;
        // Rows hold the checkbox 40 and the avatar 40; the favourite star is
        // one of the reorderable slots now, so it is not subtracted here.
        return Math.Max(0, rowWidth - 40 - 40);
    }

    static bool[] VisibleFlags() => new[]
    {
        true,
        DashboardPrefs.ShowStatus,
        DashboardPrefs.ShowActivity,
        DashboardPrefs.ShowLast,
        DashboardPrefs.ShowData,
        DashboardPrefs.GameMode,
    };

    /**
     * Applies the persisted widths, shrinking them when they no longer fit
     * (for example after a window resize) and giving the name column the rest.
     */
    void SanitizeWidths()
    {
        if (_sanitizingWidths || _dragWidths != null || !IsLoaded) return;
        double space = ColumnSpace();
        if (space <= 0) return;

        _sanitizingWidths = true;
        try
        {
            var widths = CurrentWidths();
            var visible = VisibleFlags();
            // The favourite column is always shown and keeps its 34 px.
            double six = 0;
            for (int i = 0; i < widths.Length; i++)
                if (visible[i]) six += Math.Max(DashboardPrefs.MinColumnWidth, widths[i]);

            double budget = Math.Max(0, space - MinNameWidth - StarWidth);
            if (six > budget && six > 0)
            {
                // Shrink only for this layout pass. The stored widths keep the
                // user's preference, so a wider window restores them.
                double scale = budget / six;
                for (int i = 0; i < widths.Length; i++)
                    if (visible[i])
                        widths[i] = Math.Max(DashboardPrefs.MinColumnWidth, widths[i] * scale);

                // Clamping to the minimum can push the sum back above the
                // budget; trim the surplus from the columns that still have
                // room, otherwise the table silently overflows the scroll area
                // and the last columns become unreachable.
                double sum = 0;
                for (int i = 0; i < widths.Length; i++)
                    if (visible[i]) sum += widths[i];
                double excess = sum - budget;
                if (excess > 0)
                {
                    double room = 0;
                    for (int i = 0; i < widths.Length; i++)
                        if (visible[i])
                            room += Math.Max(0, widths[i] - DashboardPrefs.MinColumnWidth);
                    if (room > 0)
                    {
                        double factor = Math.Min(1, excess / room);
                        for (int i = 0; i < widths.Length; i++)
                            if (visible[i])
                                widths[i] -= Math.Max(0,
                                    widths[i] - DashboardPrefs.MinColumnWidth) * factor;
                    }
                }
            }
            ApplyWidths(widths);
        }
        finally
        {
            _sanitizingWidths = false;
        }
    }

    /** Lays out the fixed table: the name takes the rest, the star is 34 px. */
    void ApplyWidths(double[] widths)
    {
        ColNameWidth.Width = new GridLength(1, GridUnitType.Star);
        for (int slot = 0; slot < _order.Count; slot++)
        {
            var id = _order[slot];
            AccountsHeaderGrid.ColumnDefinitions[3 + slot].Width =
                new GridLength(id == "star" ? StarWidth : 0);
        }

        foreach (var grid in _rowGrids)
        {
            if (grid.ColumnDefinitions.Count < 10) continue;
            grid.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
            for (int slot = 0; slot < _order.Count; slot++)
            {
                var id = _order[slot];
                grid.ColumnDefinitions[3 + slot].Width =
                    new GridLength(id == "star" ? StarWidth : 0);
            }
        }
    }

    static void SetWidth(ColumnDefinition column, bool visible, double width,
        double minimum = DashboardPrefs.MinColumnWidth)
    {
        column.Width = visible
            ? new GridLength(Math.Max(minimum, width))
            : new GridLength(0);
    }

    /**
     * Fills the sidebar card under "Account management". With no single
     * selection it shows the pick hint; otherwise the avatar, login and live
     * activity on top and the residual account data in an inner block.
     */
    void UpdateAccountDetails(List<AccountInfo> accounts)
    {
        AccountInfo account = null;
        if (_selected.Count == 1)
        {
            long id = _selected.First();
            account = accounts.FirstOrDefault(a => a.Id == id);
        }

        ShowAccountDetails(DetailsEmpty, DetailsBody, DetailsAvatarHost, DetailsName,
            DetailsActivityHost, DetailsFields, DetailsScroll, account);
    }

    /** Same card for the selected account of a game. */
    void UpdateGameAccountDetails()
    {
        AccountInfo account = null;
        if (_gameAccountSelected.Count == 1)
        {
            long id = _gameAccountSelected.First();
            account = _gameView.FirstOrDefault(a => a.Id == id);
        }

        ShowAccountDetails(GameDetailsEmpty, GameDetailsBody, GameDetailsAvatarHost,
            GameDetailsName, GameDetailsActivityHost, GameDetailsFields, GameDetailsScroll,
            account);
    }

    void ShowAccountDetails(StackPanel empty, Grid body, Grid avatarHost, TextBlock nameText,
        Grid activityHost, StackPanel fields, ScrollViewer scroll, AccountInfo account)
    {
        bool has = account != null;
        empty.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
        body.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        // A rebuilt card always starts at the first field, never at the offset
        // left over from the previously selected account.
        if (scroll.IsLoaded) scroll.ChangeView(null, 0, null, true);
        if (!has)
        {
            avatarHost.Children.Clear();
            activityHost.Children.Clear();
            fields.Children.Clear();
            nameText.Text = "";
            return;
        }

        avatarHost.Children.Clear();
        avatarHost.Children.Add(BuildAccountAvatar(account, 40, 0));

        nameText.Text = string.IsNullOrEmpty(account.Name) ? "—" : account.Name;

        activityHost.Children.Clear();
        activityHost.Children.Add(BuildAccountActivity(account));

        fields.Children.Clear();
        fields.Children.Add(BuildDetailRow("dash.actual", new TextBlock
        {
            Text = Strings.I[account.DataOk ? "dash.dataOk" : "dash.dataOld"],
            Foreground = (Brush)Application.Current.Resources[account.DataOk ? "AppSuccess" : "AppWarning"],
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        }));
        fields.Children.Add(BuildDetailRow("dash.labels", BuildAccountLabels(account)));
        fields.Children.Add(BuildDetailRow("dash.tagsColumn", BuildAccountTags(account)));
        fields.Children.Add(BuildDetailRow("dash.lastLoginLabel", DetailText(account.LastOnline)));
        fields.Children.Add(BuildDetailRow("dash.lastUpdatedLabel", DetailText(account.LastUpdated)));
        fields.Children.Add(BuildDetailRow("dash.favoriteLabel", DetailText(
            Strings.I[account.Favorite ? "dash.yes" : "dash.no"])));
    }

    static TextBlock DetailText(string value) => new()
    {
        Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
        Foreground = TextBrush,
        FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
    };

    /** One "label — value" line inside the account information block. */
    FrameworkElement BuildDetailRow(string labelKey, FrameworkElement value)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(124) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new TextBlock
        {
            Text = Strings.I[labelKey],
            Foreground = MutedBrush,
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        value.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(value, 1);
        row.Children.Add(value);
        return row;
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
        _rowGrids.Clear();

        _view.Clear();
        _view.AddRange(BuildView(accounts));

        AccountsTitle.Text = _tagFilter.Count > 0 || _labelFilter.Count > 0
            ? $"{Strings.I["dash.accounts"]} ({_view.Count}/{accounts.Count})"
            : $"{Strings.I["dash.accounts"]} ({accounts.Count})";
        UpdateTagFilterButton();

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
        ApplyWidths(CurrentWidths());
        UpdateControls(accounts);
        UpdateAccountDetails(accounts);
        ReloadGames();
        EnsureAvatars(accounts);
    }

    /** Favourites always come first; within groups the chosen sort applies. */
    List<AccountInfo> BuildView(List<AccountInfo> all)
    {
        var query = (_query ?? "").Trim();
        var result = new List<AccountInfo>();

        if (!string.IsNullOrEmpty(query))
            all = all.Where(a => MatchesQuery(a, query)).ToList();

        if (_tagFilter.Count > 0)
            all = all.Where(a => (a.GameTags ?? new List<string>()).Any(_tagFilter.Contains)).ToList();

        if (_labelFilter.Count > 0)
            all = all.Where(a => (a.Labels ?? new List<string>()).Any(_labelFilter.Contains)).ToList();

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
            "activity" => _sortDesc
                ? source.OrderByDescending(a => a.Online)
                    .ThenByDescending(LastSeenKey).ThenBy(a => a.Name ?? "")
                : source.OrderBy(a => a.Online)
                    .ThenBy(LastSeenKey).ThenBy(a => a.Name ?? ""),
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

    /** The account search matches the login and every label, with or without #. */
    static bool MatchesQuery(AccountInfo account, string query)
    {
        if ((account.Name ?? "").Contains(query, StringComparison.CurrentCultureIgnoreCase)) return true;
        var labelQuery = query.TrimStart('#').Trim();
        if (labelQuery.Length == 0) return false;
        return (account.Labels ?? new List<string>())
            .Any(label => label.Contains(labelQuery, StringComparison.CurrentCultureIgnoreCase));
    }

    /* ---------- search and sorting ---------- */

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _query = SearchBox.Text ?? "";
        Reload();
    }

    /* ---------- tag filter ---------- */

    void OnOpenTagFilter(object sender, RoutedEventArgs e)
    {
        // Second click on the button (or the light-dismiss click that closed it)
        // should not immediately reopen the card.
        if (_tagFilterPopup is { IsOpen: true })
        {
            CloseTagFilter();
            return;
        }
        if (Environment.TickCount64 - _tagFilterClosedAt < 200) return;

        var games = (Vault.Games ?? new List<GameEntry>())
            .OrderBy(g => g.Name ?? "", StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var root = new StackPanel { Width = 250 };
        root.Children.Add(new TextBlock
        {
            Text = Strings.I["dash.tagFilter"],
            Style = (Style)Application.Current.Resources["AppCaption"],
            Margin = new Thickness(2, 0, 0, 8),
        });

        if (games.Count == 0)
        {
            root.Children.Add(new TextBlock
            {
                Text = Strings.I["dash.tagFilterEmpty"],
                Foreground = MutedBrush,
                FontSize = 12.5,
                Margin = new Thickness(2, 4, 0, 4),
            });
        }
        else
        {
            var list = new StackPanel { Spacing = 1 };
            foreach (var game in games)
            {
                var row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var badge = TagBadge.Create(game, withTooltip: false);
                badge.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(badge);
                row.Children.Add(new TextBlock
                {
                    Text = game.Name,
                    FontSize = 11.5,
                    Foreground = MutedBrush,
                    MaxWidth = 140,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                });

                var check = new CheckBox
                {
                    Content = row,
                    MinWidth = 0,
                    MinHeight = 0,
                    Height = 27,
                    Padding = new Thickness(0, 0, 4, 0),
                    VerticalContentAlignment = VerticalAlignment.Center,
                    IsChecked = _tagFilter.Contains(game.PlaceId),
                };
                string placeId = game.PlaceId;
                check.Checked += (_, _) => SetTagFilter(placeId, true);
                check.Unchecked += (_, _) => SetTagFilter(placeId, false);
                list.Children.Add(check);
            }

            var scroll = new ScrollViewer
            {
                Content = list,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 8, 0),
            };
            var bar = new ThinScrollBar();
            var host = new Grid { MaxHeight = 220, Margin = new Thickness(0, 0, 0, 8) };
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            Grid.SetColumn(scroll, 0);
            Grid.SetColumn(bar, 1);
            host.Children.Add(scroll);
            host.Children.Add(bar);
            host.Loaded += (_, _) => bar.Attach(scroll);
            root.Children.Add(host);
        }

        var labels = Vault.Labels ?? new List<string>();
        if (labels.Count > 0)
        {
            root.Children.Add(new TextBlock
            {
                Text = Strings.I["dash.labels"],
                Style = (Style)Application.Current.Resources["AppCaption"],
                Margin = new Thickness(2, 10, 0, 6),
            });

            var labelList = new StackPanel { Spacing = 1 };
            foreach (var label in labels)
            {
                string current = label;
                var chip = BuildLabelChip(current);
                chip.Margin = new Thickness(8, 0, 0, 0);
                var check = new CheckBox
                {
                    Content = chip,
                    MinWidth = 0,
                    MinHeight = 0,
                    Height = 27,
                    Padding = new Thickness(0, 0, 4, 0),
                    VerticalContentAlignment = VerticalAlignment.Center,
                    IsChecked = _labelFilter.Contains(current),
                };
                check.Checked += (_, _) => SetLabelFilter(current, true);
                check.Unchecked += (_, _) => SetLabelFilter(current, false);
                labelList.Children.Add(check);
            }
            root.Children.Add(labelList);
        }

        var clear = new Button
        {
            Content = Strings.I["dash.tagFilterClear"],
            Style = (Style)Application.Current.Resources["AppSecondaryButton"],
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsEnabled = _tagFilter.Count > 0 || _labelFilter.Count > 0,
            Margin = new Thickness(0, 8, 0, 0),
        };
        _tagFilterClearButton = clear;
        root.Children.Add(clear);

        var cardBrush = (Brush)Application.Current.Resources["AppFlyoutCard"];
        var card = new Border
        {
            Background = cardBrush,
            BorderBrush = (Brush)Application.Current.Resources["AppBorder"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            Child = root,
        };

        var shell = new Grid();
        shell.Children.Add(card);

        // The card opens right under the button, as a normal flyout.
        var anchor = TagFilterButton.TransformToVisual(null)
            .TransformPoint(new Point(0, TagFilterButton.ActualHeight + 6));
        var popup = new Popup
        {
            Child = shell,
            IsLightDismissEnabled = true,
            XamlRoot = XamlRoot,
            HorizontalOffset = anchor.X,
            VerticalOffset = anchor.Y,
        };
        _tagFilterPopup = popup;

        clear.Click += (_, _) =>
        {
            _tagFilter.Clear();
            _labelFilter.Clear();
            UpdateTagFilterButton();
            Reload();
            CloseTagFilter();
        };

        popup.Closed += (_, _) =>
        {
                if (_tagFilterPopup == popup) _tagFilterPopup = null;
            _tagFilterClosedAt = Environment.TickCount64;
        };

        // Gentle drop-down: the card grows from its top-left corner and
        // fades in, in the same rhythm as the rest of the app.
        var scale = new ScaleTransform { ScaleX = 0.92, ScaleY = 0.92 };
        var shift = new TranslateTransform { Y = -8 };
        var transform = new TransformGroup();
        transform.Children.Add(scale);
        transform.Children.Add(shift);
        card.RenderTransformOrigin = new Point(0, 0);
        card.RenderTransform = transform;
        card.Opacity = 0;
        popup.Opened += (_, _) =>
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var story = new Storyboard();
            void Animate(DependencyObject target, string property,
                double to, int ms)
            {
                var animation = new DoubleAnimation
                {
                    To = to,
                    Duration = TimeSpan.FromMilliseconds(ms),
                    EasingFunction = ease,
                };
                Storyboard.SetTarget(animation, target);
                Storyboard.SetTargetProperty(animation, property);
                story.Children.Add(animation);
            }
            Animate(scale, "ScaleX", 1, 180);
            Animate(scale, "ScaleY", 1, 180);
            Animate(shift, "Y", 0, 200);
            Animate(card, "Opacity", 1, 160);
            story.Begin();
        };

        popup.IsOpen = true;
    }

    void CloseTagFilter()
    {
        if (_tagFilterPopup is { IsOpen: true }) _tagFilterPopup.IsOpen = false;
    }

    void SetTagFilter(string placeId, bool selected)
    {
        if (selected) _tagFilter.Add(placeId);
        else _tagFilter.Remove(placeId);
        if (_tagFilterClearButton != null)
            _tagFilterClearButton.IsEnabled = _tagFilter.Count > 0 || _labelFilter.Count > 0;
        UpdateTagFilterButton();
        Reload();
    }

    void SetLabelFilter(string label, bool selected)
    {
        if (selected) _labelFilter.Add(label);
        else _labelFilter.Remove(label);
        if (_tagFilterClearButton != null)
            _tagFilterClearButton.IsEnabled = _tagFilter.Count > 0 || _labelFilter.Count > 0;
        UpdateTagFilterButton();
        Reload();
    }

    /** Active filter gets the accent tint, so it is obvious why the list is shorter. */
    void UpdateTagFilterButton()
    {
        if (TagFilterButton == null) return;
        bool active = _tagFilter.Count > 0 || _labelFilter.Count > 0;
        if (active)
        {
            var accent = AccentColor;
            TagFilterButton.Background = new SolidColorBrush(
                Color.FromArgb(0x33, accent.R, accent.G, accent.B));
            TagFilterButton.BorderBrush = new SolidColorBrush(
                Color.FromArgb(0x99, accent.R, accent.G, accent.B));
            TagFilterButton.Foreground = new SolidColorBrush(Colors.White);
        }
        else
        {
            TagFilterButton.ClearValue(Control.BackgroundProperty);
            TagFilterButton.ClearValue(Control.BorderBrushProperty);
            TagFilterButton.ClearValue(Control.ForegroundProperty);
        }
    }

    void OnSortName(object sender, TappedRoutedEventArgs e) { e.Handled = true; SetSort("name"); }
    void OnSortStatus(object sender, TappedRoutedEventArgs e)
    {
        e.Handled = true;
        if (!ConsumeHeaderTap()) SetSort("status");
    }
    void OnSortActivity(object sender, TappedRoutedEventArgs e)
    {
        e.Handled = true;
        if (!ConsumeHeaderTap()) SetSort("activity");
    }
    void OnSortLast(object sender, TappedRoutedEventArgs e)
    {
        e.Handled = true;
        if (!ConsumeHeaderTap()) SetSort("last");
    }
    void OnSortData(object sender, TappedRoutedEventArgs e)
    {
        e.Handled = true;
        if (!ConsumeHeaderTap()) SetSort("data");
    }

    void SetSort(string column)
    {
        if (_sortColumn == column)
        {
            _sortDesc = !_sortDesc;
        }
        else
        {
            _sortColumn = column;
            // For status, activity, date and data, "online/newest/current first" is more useful.
            _sortDesc = column is "status" or "activity" or "last" or "data";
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
            ("activity", SortActivityIcon),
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

    /* ---------- column hover highlight ---------- */

    /**
     * Light that is strongest at the top of the column and fades to fully
     * transparent at the bottom, so the column reads as one soft band instead
     * of a hard rectangle floating over the table.
     */
    static LinearGradientBrush BandBrush(byte topAlpha)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0.5, 0),
            EndPoint = new Point(0.5, 1),
        };
        brush.GradientStops.Add(new GradientStop
        {
            Offset = 0,
            Color = Color.FromArgb(topAlpha, 0xFF, 0xFF, 0xFF),
        });
        brush.GradientStops.Add(new GradientStop
        {
            Offset = 1,
            Color = Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
        });
        return brush;
    }

    static readonly LinearGradientBrush HoverBandBrush = BandBrush(0x33);
    static readonly LinearGradientBrush ReorderBandBrush = BandBrush(0x4D);

    int _hoverSlot = -1;

    /**
     * Highlights the column only while the pointer is over its header. The
     * pointer position is converted to a column slot, and the band geometry is
     * refreshed from the same widths the header uses, so it cannot lag behind
     * a resize or float away from the column.
     */
    void OnTablePointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_reordering) return;

        // Only the header area triggers the highlight.
        var p = e.GetCurrentPoint(AccountsHeaderGrid).Position;
        double contentX = p.X - AccountsHeaderGrid.Padding.Left;
        if (p.Y < 0 || p.Y > AccountsHeaderGrid.ActualHeight ||
            contentX < 0 || contentX > AccountsHeaderGrid.ActualWidth)
        {
            HideColumnBand();
            return;
        }

        double x = 0;
        for (int i = 0; i < AccountsHeaderGrid.ColumnDefinitions.Count; i++)
        {
            double width = AccountsHeaderGrid.ColumnDefinitions[i].ActualWidth;
            if (contentX >= x && contentX < x + width)
            {
                if (i >= 3 && i < 3 + _order.Count && VisibleOf(IdAt(i - 3)))
                    ShowColumnBand(i - 3);
                else
                    HideColumnBand();
                return;
            }
            x += width;
        }
        HideColumnBand();
    }

    void ShowColumnBand(int slot)
    {
        _hoverSlot = slot;
        ColumnBand.Background = HoverBandBrush;
        ColumnBand.Visibility = Visibility.Visible;
        RefreshColumnBand(DisplayedWidths(), ColNameWidth.ActualWidth);
    }

    /**
     * Places the band over the hovered slot using the widths that are being
     * applied right now. Called from the resize path as well, so the band moves
     * together with the column while its divider is dragged.
     */
    void RefreshColumnBand(double[] widths, double nameWidth)
    {
        if (_hoverSlot < 0 || _hoverSlot >= _order.Count) return;

        double x = 40 + (DashboardPrefs.ShowAvatar ? 40 : 0) + nameWidth;
        for (int slot = 0; slot < _hoverSlot; slot++)
            x += SlotWidth(_order[slot], widths);
        double width = SlotWidth(_order[_hoverSlot], widths);

        double height = ColumnBandLayer.ActualHeight > 0
            ? ColumnBandLayer.ActualHeight
            : AccountsHeaderGrid.ActualHeight + AccountsScroll.ActualHeight;

        Canvas.SetLeft(ColumnBand, AccountsHeaderGrid.Padding.Left + x);
        Canvas.SetTop(ColumnBand, 0);
        ColumnBand.Width = Math.Max(0, width);
        ColumnBand.Height = height;
    }

    void HideColumnBand()
    {
        if (_reordering) return;
        _hoverSlot = -1;
        ColumnBand.Visibility = Visibility.Collapsed;
    }

    /* ---------- drag a header to reorder columns ---------- */

    string _reorderColumn;
    FrameworkElement _reorderHeader;
    double _reorderStartX;
    double _reorderGrab;
    bool _reordering;
    bool _suppressHeaderTap;

    void AttachColumnReorder()
    {
        foreach (var id in DashboardPrefs.OrderIds)
            AttachReorder(HeaderOf(id), id);
        AccountsHeaderGrid.PointerMoved += OnHeaderReorderMove;
        AccountsHeaderGrid.PointerReleased += OnHeaderReorderEnd;
        AccountsHeaderGrid.PointerCanceled += (_, _) => CancelReorder();
    }

    void AttachReorder(FrameworkElement header, string id)
    {
        header.PointerPressed += (s, e) =>
        {
            if (!e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) return;
            _reorderColumn = id;
            _reorderHeader = header;
            _reorderStartX = e.GetCurrentPoint(AccountsHeaderGrid).Position.X;
            // Remember where inside the column the pointer grabbed it, so the
            // silhouette follows the hand instead of jumping to the left edge.
            _reorderGrab = _reorderStartX - AccountsHeaderGrid.Padding.Left -
                ColumnLeft(SlotOf(id));
            // A plain click still sorts: the press is deliberately not handled.
            _suppressHeaderTap = false;
        };
    }

    void OnHeaderReorderMove(object sender, PointerRoutedEventArgs e)
    {
        if (_reorderColumn == null) return;
        if (!e.GetCurrentPoint(AccountsHeaderGrid).Properties.IsLeftButtonPressed)
        {
            CancelReorder();
            return;
        }

        double x = e.GetCurrentPoint(AccountsHeaderGrid).Position.X;
        if (!_reordering && Math.Abs(x - _reorderStartX) < 8) return;

        if (!_reordering)
        {
            _reordering = true;
            _reorderHeader?.CapturePointer(e.Pointer);
            _hoverSlot = -1;
            ShowColumnGhost(_reorderColumn);
            ColumnBand.Visibility = Visibility.Collapsed;
        }

        ShowReorderBand(SlotAt(x), x);
        e.Handled = true;
    }

    /** Left edge of a slot in header content coordinates (padding excluded). */
    double ColumnLeft(int slot)
    {
        double x = 0;
        for (int i = 0; i < 3 + slot; i++)
            x += AccountsHeaderGrid.ColumnDefinitions[i].ActualWidth;
        return x;
    }

    /** Slot (0 based) under the pointer, measured across columns 3..9. */
    int SlotAt(double pointerX)
    {
        double contentX = pointerX - AccountsHeaderGrid.Padding.Left;
        double x = 0;
        for (int i = 0; i < 3; i++)
            x += AccountsHeaderGrid.ColumnDefinitions[i].ActualWidth;
        for (int slot = 0; slot < _order.Count; slot++)
        {
            double width = AccountsHeaderGrid.ColumnDefinitions[3 + slot].ActualWidth;
            if (contentX < x + width / 2) return slot;
            x += width;
        }
        return _order.Count - 1;
    }

    /** Glyph that represents a column in the drag silhouette. */
    static string GlyphOf(string id) => id switch
    {
        "labels" => "\uE8EC",
        "status" => "\uE930",
        "activity" => "\uE9D9",
        "last" => "\uE823",
        "data" => "\uE8A5",
        "tags" => "\uE7FC",
        _ => "\uE734",
    };

    /** Prepares the translucent column silhouette shown while reordering. */
    void ShowColumnGhost(string id)
    {
        var accent = AccentColor;
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0.5, 0),
            EndPoint = new Point(0.5, 1),
        };
        brush.GradientStops.Add(new GradientStop
        {
            Offset = 0,
            Color = Color.FromArgb(0x59, accent.R, accent.G, accent.B),
        });
        brush.GradientStops.Add(new GradientStop
        {
            Offset = 1,
            Color = Color.FromArgb(0x10, accent.R, accent.G, accent.B),
        });
        ColumnGhost.Background = brush;
        ColumnGhost.BorderBrush = new SolidColorBrush(
            Color.FromArgb(0xCC, accent.R, accent.G, accent.B));
        ColumnGhostIcon.Glyph = GlyphOf(id);
        ColumnGhostIcon.Foreground = new SolidColorBrush(Colors.White);
        ColumnGhost.Visibility = Visibility.Visible;
    }

    /** Keeps the silhouette under the pointer, clamped to the table width. */
    void MoveColumnGhost(double headerX)
    {
        double contentWidth = Math.Max(0, AccountsHeaderGrid.ActualWidth -
            AccountsHeaderGrid.Padding.Left - AccountsHeaderGrid.Padding.Right);
        double width = AccountsHeaderGrid.ColumnDefinitions[
            3 + SlotOf(_reorderColumn)].ActualWidth;
        if (width <= 0) width = DashboardPrefs.MinColumnWidth;

        double left = headerX - AccountsHeaderGrid.Padding.Left - _reorderGrab;
        left = Math.Clamp(left, 0, Math.Max(0, contentWidth - width));

        double height = ColumnBandLayer.ActualHeight > 0
            ? ColumnBandLayer.ActualHeight
            : AccountsHeaderGrid.ActualHeight + AccountsScroll.ActualHeight;

        Canvas.SetLeft(ColumnGhost, AccountsHeaderGrid.Padding.Left + left);
        Canvas.SetTop(ColumnGhost, 0);
        ColumnGhost.Width = width;
        ColumnGhost.Height = height;
    }

    void ShowReorderBand(int slot, double pointerX)
    {
        int from = SlotOf(_reorderColumn);
        double offsetX = ColumnLeft(slot);
        double width = AccountsHeaderGrid.ColumnDefinitions[3 + slot].ActualWidth;
        if (width <= 0) width = DashboardPrefs.MinColumnWidth;

        double height = ColumnBandLayer.ActualHeight > 0
            ? ColumnBandLayer.ActualHeight
            : AccountsHeaderGrid.ActualHeight + AccountsScroll.ActualHeight;

        // A soft gradient over the slot the column will take.
        ColumnBand.Background = ReorderBandBrush;
        Canvas.SetLeft(ColumnBand, AccountsHeaderGrid.Padding.Left + offsetX);
        Canvas.SetTop(ColumnBand, 0);
        ColumnBand.Width = width;
        ColumnBand.Height = height;
        ColumnBand.Visibility = Visibility.Visible;

        // A crisp accent line on the edge where the column will land.
        double boundary = slot < from
            ? offsetX
            : slot > from ? offsetX + width : offsetX;
        DropLine.Background = new SolidColorBrush(AccentColor);
        Canvas.SetLeft(DropLine, AccountsHeaderGrid.Padding.Left + boundary - 1);
        Canvas.SetTop(DropLine, 0);
        DropLine.Height = height;
        DropLine.Visibility = Visibility.Visible;

        MoveColumnGhost(pointerX);
    }

    void OnHeaderReorderEnd(object sender, PointerRoutedEventArgs e)
    {
        if (_reorderColumn == null) return;
        var id = _reorderColumn;
        bool moved = _reordering;

        if (moved)
        {
            int target = SlotAt(e.GetCurrentPoint(AccountsHeaderGrid).Position.X);
            _reordering = false;
            _reorderHeader?.ReleasePointerCapture(e.Pointer);
            _reorderColumn = null;
            _reorderHeader = null;
            _suppressHeaderTap = true;
            HideReorderVisuals();
            MoveColumn(id, target);
            e.Handled = true;
        }
        else
        {
            _reorderColumn = null;
            _reorderHeader = null;
        }
    }

    void CancelReorder()
    {
        if (_reordering)
        {
            try { _reorderHeader?.ReleasePointerCaptures(); } catch { }
        }
        _reordering = false;
        _reorderColumn = null;
        _reorderHeader = null;
        HideReorderVisuals();
    }

    void HideReorderVisuals()
    {
        _hoverSlot = -1;
        ColumnGhost.Visibility = Visibility.Collapsed;
        DropLine.Visibility = Visibility.Collapsed;
        ColumnBand.Visibility = Visibility.Collapsed;
        ColumnBand.Background = HoverBandBrush;
    }

    /** Moves a column to the slot it was dropped on and rebuilds the table. */
    void MoveColumn(string id, int target)
    {
        int from = _order.IndexOf(id);
        if (from < 0) return;
        target = Math.Clamp(target, 0, _order.Count - 1);

        _order.RemoveAt(from);
        _order.Insert(target, id);
        DashboardPrefs.SaveOrder(string.Join(",", _order));
        ApplyColumnOrder();
        ApplyColumnVisibility();
        if (IsLoaded) Reload();
    }

    bool ConsumeHeaderTap()
    {
        if (!_suppressHeaderTap) return false;
        _suppressHeaderTap = false;
        return true;
    }

    static FrameworkElement BuildSpacer() => new Border { Height = 8 };

    /**
     * Live activity of the account: the experience it is playing right now,
     * "online" when it is only on the website, or how long ago it was seen.
     */
    FrameworkElement BuildAccountActivity(AccountInfo account)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };

        string text;
        string tooltip;
        if (!string.IsNullOrWhiteSpace(account.ActivityGame))
        {
            text = account.ActivityGame;
            tooltip = Strings.I.F("dash.activityInGame", account.ActivityGame);
        }
        else if (account.Online)
        {
            text = Strings.I["dash.activityOnline"];
            tooltip = Strings.I["dash.activityOnline"];
        }
        else
        {
            text = LastSeenText(account.LastSeen);
            tooltip = LastSeenExact(account.LastSeen);
        }

        panel.Children.Add(new Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = (Brush)Application.Current.Resources[account.Online ? "AppSuccess" : "AppMuted"],
            VerticalAlignment = VerticalAlignment.Center,
        });
        panel.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = account.Online ? TextBrush : MutedBrush,
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        ToolTipService.SetToolTip(panel, tooltip);
        return panel;
    }

    /** Short relative time for the activity column: just now, 5 min, 3 h, 2 d. */
    static string LastSeenText(string iso)
    {
        if (!TryParseSeen(iso, out var when)) return Strings.I["dash.offline"];
        var delta = DateTimeOffset.UtcNow - when;
        if (delta < TimeSpan.Zero) delta = TimeSpan.Zero;

        var s = Strings.I;
        if (delta.TotalMinutes < 1) return s["dash.activityNow"];
        if (delta.TotalMinutes < 60) return s.F("dash.activityMin", (int)delta.TotalMinutes);
        if (delta.TotalHours < 24) return s.F("dash.activityHour", (int)delta.TotalHours);
        if (delta.TotalDays < 7) return s.F("dash.activityDay", (int)delta.TotalDays);
        return when.ToLocalTime().ToString("dd.MM.yyyy");
    }

    /** Absolute last-seen time for the tooltip; "—" when it was never recorded. */
    static string LastSeenExact(string iso) =>
        TryParseSeen(iso, out var when)
            ? Strings.I.F("dash.activitySeen", when.ToLocalTime().ToString("dd.MM.yyyy HH:mm"))
            : "—";

    static bool TryParseSeen(string iso, out DateTimeOffset when) =>
        DateTimeOffset.TryParse(iso ?? "",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal |
            System.Globalization.DateTimeStyles.AdjustToUniversal, out when);

    /** Activity sorting: online accounts first, then the most recently seen. */
    static DateTimeOffset LastSeenKey(AccountInfo account) =>
        TryParseSeen(account.LastSeen, out var when) ? when : DateTimeOffset.MinValue;

    /**
     * Tag column of the main accounts table. Only shown in games mode: one
     * compact counter badge whose tooltip opens the grid of bound games.
     */
    FrameworkElement BuildAccountTags(AccountInfo account)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };

        var games = new List<GameEntry>();
        var catalog = Vault.Games ?? new List<GameEntry>();
        foreach (var placeId in account?.GameTags ?? new List<string>())
        {
            var game = catalog.FirstOrDefault(g => g.PlaceId == placeId);
            if (game != null) games.Add(game);
        }

        if (games.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "—",
                Foreground = MutedBrush,
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center,
            });
            return panel;
        }

        panel.Children.Add(TagBadge.Count(games));
        return panel;
    }

    /** Round cached avatar with a neutral placeholder until the image arrives. */
    FrameworkElement BuildAccountAvatar(AccountInfo account, double size = 26, double right = 8)
    {
        var frame = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x1A, 0x1C, 0x24)),
            BorderBrush = SubtleBrush,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, right, 0),
        };

        var path = AvatarCatalog.PathFor(account.AvatarFile);
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            frame.Child = new Image
            {
                Source = new BitmapImage(new Uri(path)),
                Stretch = Stretch.UniformToFill,
            };
        }
        else
        {
            frame.Child = new FontIcon
            {
                Glyph = "\uE77B",
                FontSize = Math.Round(size * 0.54),
                Foreground = MutedBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }
        return frame;
    }

    /** Login only; the main table renders labels in their own column. */
    FrameworkElement BuildAccountNamePlain(AccountInfo account)
    {
        var name = new TextBlock
        {
            Text = string.IsNullOrEmpty(account.Name) ? "—" : account.Name,
            Foreground = TextBrush,
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 10, 0),
        };
        AttachTrimTooltip(name);
        return name;
    }

    /**
     * Tooltip with the full value, shown only when the column is too narrow
     * and the ellipsis actually cuts the text.
     */
    static void AttachTrimTooltip(TextBlock text)
    {
        void Refresh() => ToolTipService.SetToolTip(
            text, text.IsTextTrimmed ? text.Text : null);
        text.SizeChanged += (_, _) => Refresh();
        text.Loaded += (_, _) => Refresh();
    }

    /**
     * Label column: as many chips as fit in one line, then a "+N" counter.
     * The tooltip always lists every label of the account.
     */
    FrameworkElement BuildAccountLabels(AccountInfo account)
    {
        var labels = account.Labels ?? new List<string>();
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var host = new Border
        {
            Child = panel,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        // The column can be resized, so the chips are re-laid out on every
        // width change: as many as fit, then a "+N" counter. The full list is
        // always available in the tooltip.
        double lastWidth = -1;
        void Render()
        {
            double avail = Math.Max(0, host.ActualWidth - 10);
            if (Math.Abs(avail - lastWidth) < 1) return;
            lastWidth = avail;

            panel.Children.Clear();
            if (labels.Count == 0)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = "—",
                    Foreground = MutedBrush,
                    FontSize = 13.5,
                    VerticalAlignment = VerticalAlignment.Center,
                });
                return;
            }

            // Measure the real chips, not an estimate, so nothing gets clipped.
            var chips = labels.Select(label => (FrameworkElement)BuildLabelChip(label)).ToList();
            var counter = BuildLabelCountChip(labels.Count);
            var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);
            foreach (var chip in chips) chip.Measure(unbounded);
            counter.Measure(unbounded);
            double counterWidth = counter.DesiredSize.Width;

            int shown = 0;
            double used = 0;
            for (int i = 0; i < chips.Count; i++)
            {
                double gap = shown > 0 ? 4 : 0;
                double reserve = i < chips.Count - 1 ? 4 + counterWidth : 0;
                if (used + gap + chips[i].DesiredSize.Width + reserve > avail) break;
                used += gap + chips[i].DesiredSize.Width;
                shown++;
            }

            if (shown == 0)
            {
                // Only a counter fits: show it so the user knows more exist.
                if (chips.Count > 1 && counterWidth <= avail)
                {
                    panel.Children.Add(counter);
                    return;
                }
                shown = 1;
            }

            for (int i = 0; i < shown; i++)
                panel.Children.Add(chips[i]);

            int extra = labels.Count - shown;
            if (extra > 0) panel.Children.Add(BuildLabelCountChip(extra));
        }

        host.SizeChanged += (_, e) =>
        {
            host.Clip = new RectangleGeometry
            {
                Rect = new Rect(0, 0, Math.Max(0, e.NewSize.Width), Math.Max(0, e.NewSize.Height)),
            };
            Render();
        };
        Render();

        if (labels.Count > 0)
            ToolTipService.SetToolTip(host, string.Join("  ", labels.Select(l => "#" + l)));

        return host;
    }

    static FrameworkElement BuildLabelCountChip(int extra)
    {
        return new Border
        {
            Height = 18,
            Padding = new Thickness(5, 0, 5, 0),
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "+" + extra,
                FontSize = 10.5,
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    /** Login plus its #labels, with the name trimming when labels take space. */
    FrameworkElement BuildAccountName(AccountInfo account)
    {        var grid = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var name = new TextBlock
        {
            Text = string.IsNullOrEmpty(account.Name) ? "—" : account.Name,
            Foreground = TextBrush,
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        grid.Children.Add(name);

        var labels = account.Labels ?? new List<string>();
        if (labels.Count > 0)
        {
            var chips = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center,
            };
            foreach (var label in labels)
                chips.Children.Add(BuildLabelChip(label));
            Grid.SetColumn(chips, 1);
            grid.Children.Add(chips);
        }
        return grid;
    }

    static FrameworkElement BuildLabelChip(string label)
    {
        return new Border
        {
            Height = 18,
            Padding = new Thickness(5, 0, 5, 0),
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.FromArgb(0x2E, AccentColor.R, AccentColor.G, AccentColor.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, AccentColor.R, AccentColor.G, AccentColor.B)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "#" + label,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xE6, 0xEE, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    readonly HashSet<long> _avatarAttempted = new();
    bool _avatarFetching;

    /** Fetches missing avatars in the background, then repaints the rows once. */
    void EnsureAvatars(List<AccountInfo> accounts)
    {
        if (_avatarFetching || accounts == null) return;

        var missing = accounts
            .Where(a => a.UserId > 0 && !_avatarAttempted.Contains(a.UserId) && !AvatarCatalog.HasFile(a))
            .ToList();
        if (missing.Count == 0) return;

        foreach (var account in missing) _avatarAttempted.Add(account.UserId);
        _avatarFetching = true;

        _ = Task.Run(() =>
        {
            bool changed = false;
            foreach (var account in missing)
            {
                try { if (AvatarCatalog.Refresh(account)) changed = true; }
                catch (Exception ex) { CoreHost.Log("avatar fetch: " + ex.Message); }
            }

            DispatcherQueue.TryEnqueue(() =>
            {
                _avatarFetching = false;
                if (!changed) return;
                Vault.Save();
                Reload();
                if (_openGameId != null) ReloadGameAccounts();
            });
        });
    }

    /** Row context menu: refresh, toggle a configured label, delete. */
    MenuFlyout BuildAccountMenu(AccountInfo account)
    {
        var s = Strings.I;
        var menu = new MenuFlyout();

        var refresh = new MenuFlyoutItem
        {
            Text = s["dash.refresh"],
            Icon = new FontIcon { Glyph = "\uE72C" },
        };
        refresh.Click += async (_, _) => await RefreshAccountAsync(account);
        menu.Items.Add(refresh);

        var labels = new MenuFlyoutSubItem
        {
            Text = s["dash.labels"],
            Icon = new FontIcon { Glyph = "\uE8EC" },
        };
        var configured = Vault.Labels;
        if (configured.Count == 0)
        {
            labels.Items.Add(new MenuFlyoutItem
            {
                Text = s["dash.labelNone"],
                IsEnabled = false,
            });
        }
        else
        {
            foreach (var label in configured)
            {
                var item = new ToggleMenuFlyoutItem
                {
                    Text = "#" + label,
                    IsChecked = (account.Labels ?? new List<string>())
                        .Any(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase)),
                };
                item.Click += (_, _) =>
                {
                    Vault.ToggleAccountLabel(account.Id, label);
                    Reload();
                    if (_openGameId != null) ReloadGameAccounts();
                };
                labels.Items.Add(item);
            }
        }
        menu.Items.Add(labels);

        menu.Items.Add(new MenuFlyoutSeparator());

        var delete = new MenuFlyoutItem
        {
            Text = s["dash.delete"],
            Icon = new FontIcon { Glyph = "\uE74D" },
        };
        delete.Click += async (_, _) => await DeleteAccountAsync(account);
        menu.Items.Add(delete);
        return menu;
    }

    async Task DeleteAccountAsync(AccountInfo account)
    {
        var s = Strings.I;
        var confirm = new ConfirmWindow(
            s["dash.deleteHeading"],
            s["dash.deleteHeading"],
            s.F("dash.deleteOne", account.Name),
            s["dash.delete"],
            danger: true);
        if (!await confirm.ShowAsync()) return;

        Vault.Remove(new[] { account.Id });
        AvatarCatalog.Delete(account);
        _selected.Remove(account.Id);
        _gameAccountSelected.Remove(account.Id);
        Reload();
        if (_openGameId != null) ReloadGameAccounts();
    }

    FrameworkElement BuildRow(AccountInfo account, int index)
    {
        bool selected = _selected.Contains(account.Id);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
            MinWidth = MinNameWidth,
        });
        // Optional columns follow the same order as the header.
        foreach (var id in _order)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = id == "star" ? new GridLength(StarWidth) : new GridLength(0),
            });
        }
        _rowGrids.Add(grid);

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

        var avatar = BuildAccountAvatar(account);
        Grid.SetColumn(avatar, 1);
        grid.Children.Add(avatar);

        var name = BuildAccountNamePlain(account);
        Grid.SetColumn(name, 2);
        grid.Children.Add(name);

        // The table keeps only the core format: avatar, username, favourite.
        // Everything else lives in the account details block in the sidebar.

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
        Grid.SetColumn(star, 3 + SlotOf("star"));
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
        row.PointerReleased += (s, e) =>
        {
            var point = e.GetCurrentPoint(row);
            if (point.Properties.PointerUpdateKind !=
                Microsoft.UI.Input.PointerUpdateKind.RightButtonReleased) return;
            e.Handled = true;
            ShowAccountMenu(account, row, point.Position);
        };
        return row;
    }

    /** Opens the row menu at the pointer; used by both account tables. */
    void ShowAccountMenu(AccountInfo account, FrameworkElement target, Point position)
    {
        CoreHost.Log("row menu requested for " + account.Name);
        var menu = BuildAccountMenu(account);
        menu.XamlRoot = target.XamlRoot;
        menu.ShowAt(target, new FlyoutShowOptions { Position = position });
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
        FocusSelf();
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
    {
        FocusSelf();
        bool additive = IsCtrlDown();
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

    /* ---------- keyboard shortcuts ---------- */

    /**
     * Dashboard hotkeys, forwarded from the main window's preview key handler:
     * Ctrl+F search, Ctrl+, settings, F5 refresh, Esc back/clear,
     * arrows move the cursor, Space toggles, Ctrl+A selects all,
     * Enter launches/connects, Ctrl+D toggles favourite, Delete removes.
     */
    public void HandleKey(KeyRoutedEventArgs e)
    {
        if (ModalOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                CloseModal();
            }
            return;
        }
        if (_dialogOpen) return;

        bool ctrl = IsCtrlDown();
        bool textInput = IsTextInputFocused();

        if (ctrl && e.Key == VirtualKey.F)
        {
            e.Handled = true;
            FocusActiveSearch();
            return;
        }
        if (ctrl && (int)e.Key == 188) // VK_OEM_COMMA
        {
            e.Handled = true;
            SettingsRequested?.Invoke();
            return;
        }
        if (e.Key == VirtualKey.F5)
        {
            e.Handled = true;
            RefreshActive();
            return;
        }
        if (e.Key == VirtualKey.Escape)
        {
            if (HandleEscape()) e.Handled = true;
            return;
        }

        bool gameDetail = GamesPage.Visibility == Visibility.Visible &&
                          GameDetailPage.Visibility == Visibility.Visible;
        bool gamesShelf = GamesPage.Visibility == Visibility.Visible && !gameDetail;
        bool accountsPage = DashBody.Visibility == Visibility.Visible;

        // Down from a search box drops the cursor into the list below it.
        if (textInput && e.Key == VirtualKey.Down && IsSearchBoxFocused())
        {
            FocusSelf();
            textInput = false;
        }
        if (textInput) return;

        if (gamesShelf)
        {
            if (e.Key == VirtualKey.Delete && _gamesSelectMode && _gameSelected.Count > 0)
            {
                e.Handled = true;
                OnDeleteSelectedGames(DeleteSelectedGamesButton, null);
            }
            return;
        }

        if (gameDetail)
        {
            if (ctrl && e.Key == VirtualKey.A)
            {
                e.Handled = true;
                SelectAllGameAccounts();
            }
            else if (e.Key == VirtualKey.Up) { e.Handled = true; MoveGameCursor(-1); }
            else if (e.Key == VirtualKey.Down) { e.Handled = true; MoveGameCursor(1); }
            else if (e.Key == VirtualKey.Space) { e.Handled = true; ToggleGameCursor(); }
            else if (e.Key == VirtualKey.Enter && _gameAccountSelected.Count == 1)
            {
                e.Handled = true;
                _ = ConnectGameAccountAsync();
            }
            else if (ctrl && e.Key == VirtualKey.D) { e.Handled = true; ToggleFavorite(_gameAccountSelected); }
            else if (e.Key == VirtualKey.Delete && _gameAccountSelected.Count > 0)
            {
                e.Handled = true;
                OnUnbindGameAccounts(GameUnbindButton, null);
            }
            return;
        }

        if (!accountsPage) return;

        if (ctrl && e.Key == VirtualKey.A)
        {
            e.Handled = true;
            SelectAllAccounts();
        }
        else if (e.Key == VirtualKey.Up) { e.Handled = true; MoveAccountCursor(-1); }
        else if (e.Key == VirtualKey.Down) { e.Handled = true; MoveAccountCursor(1); }
        else if (e.Key == VirtualKey.Space) { e.Handled = true; ToggleAccountCursor(); }
        else if (e.Key == VirtualKey.Enter && _selected.Count == 1)
        {
            e.Handled = true;
            LaunchSelected();
        }
        else if (ctrl && e.Key == VirtualKey.D) { e.Handled = true; ToggleFavorite(_selected); }
        else if (e.Key == VirtualKey.Delete && _selected.Count > 0)
        {
            e.Handled = true;
            OnDeleteAccounts(DeleteButton, null);
        }
    }

    void FocusSelf() => Focus(FocusState.Programmatic);

    object FocusedElement()
    {
        var root = XamlRoot;
        return root == null ? null : FocusManager.GetFocusedElement(root);
    }

    bool IsTextInputFocused()
    {
        var focused = FocusedElement() as DependencyObject;
        for (int depth = 0; depth < 4 && focused != null; depth++)
        {
            if (focused is TextBox || focused is PasswordBox ||
                focused is RichEditBox || focused is AutoSuggestBox)
                return true;
            try { focused = VisualTreeHelper.GetParent(focused); }
            catch { focused = null; }
        }
        return false;
    }

    bool IsSearchBoxFocused()
    {
        var focused = FocusedElement();
        return ReferenceEquals(focused, SearchBox) ||
               ReferenceEquals(focused, GameSearchBox) ||
               ReferenceEquals(focused, GameAccountSearchBox);
    }

    void FocusActiveSearch()
    {
        if (GamesPage.Visibility == Visibility.Visible)
        {
            if (GameDetailPage.Visibility == Visibility.Visible)
            {
                GameAccountSearchBox.Focus(FocusState.Programmatic);
                GameAccountSearchBox.SelectAll();
            }
            else
            {
                GameSearchBox.Focus(FocusState.Programmatic);
                GameSearchBox.SelectAll();
            }
            return;
        }
        SearchBox.Focus(FocusState.Programmatic);
        SearchBox.SelectAll();
    }

    void RefreshActive()
    {
        if (GamesPage.Visibility == Visibility.Visible)
        {
            if (GameDetailPage.Visibility == Visibility.Visible && GameRefreshButton.IsEnabled)
                OnRefreshGame(GameRefreshButton, null);
            return;
        }
        if (_selected.Count != 1)
        {
            Status(Strings.I["dash.refreshHint"], "idle");
            return;
        }
        OnRefreshAccount(RefreshButton, null);
    }

    /** Esc: modal, tag popup, detail selection/page, shelf select mode, search, filters. */
    bool HandleEscape()
    {
        if (GamesPage.Visibility == Visibility.Visible)
        {
            if (GameDetailPage.Visibility == Visibility.Visible)
            {
                // The private server link field cancels its own edit on Esc.
                if (PrivateEditing) return false;
                if (_gameAccountSelected.Count > 0)
                {
                    _gameAccountSelected.Clear();
                    _gameLastIndex = -1;
                    ReloadGameAccounts();
                    return true;
                }
                CloseGameDetail();
                return true;
            }
            if (_gamesSelectMode)
            {
                ExitGameSelection();
                ReloadGames();
                return true;
            }
            if (!string.IsNullOrEmpty(GameSearchBox.Text))
            {
                GameSearchBox.Text = "";
                return true;
            }
            return false;
        }

        if (_tagFilterPopup is { IsOpen: true })
        {
            CloseTagFilter();
            return true;
        }
        if (_selected.Count > 0)
        {
            _selected.Clear();
            _lastIndex = -1;
            if (_manageMode != null)
            {
                _manageMode = null;
                _animateManageCollapse = true;
            }
            UpdateStatusText();
            Reload();
            return true;
        }
        if (!string.IsNullOrEmpty(SearchBox.Text))
        {
            SearchBox.Text = "";
            return true;
        }
        if (_tagFilter.Count > 0 || _labelFilter.Count > 0)
        {
            _tagFilter.Clear();
            _labelFilter.Clear();
            UpdateTagFilterButton();
            Reload();
            return true;
        }
        return false;
    }

    void SelectAllAccounts()
    {
        if (_view.Count == 0) return;
        _selected.Clear();
        foreach (var a in _view) _selected.Add(a.Id);
        _lastIndex = _view.Count - 1;
        UpdateStatusText();
        Reload();
    }

    void SelectAllGameAccounts()
    {
        if (_gameView.Count == 0) return;
        foreach (var a in _gameView) _gameAccountSelected.Add(a.Id);
        _gameLastIndex = _gameView.Count - 1;
        ReloadGameAccounts();
    }

    void MoveAccountCursor(int delta)
    {
        if (_view.Count == 0) return;
        int current = _lastIndex;
        if (current < 0 || current >= _view.Count)
        {
            current = _selected.Count == 1
                ? _view.FindIndex(a => a.Id == _selected.First())
                : -1;
        }
        int next = current < 0
            ? (delta > 0 ? 0 : _view.Count - 1)
            : Math.Clamp(current + delta, 0, _view.Count - 1);
        long id = _view[next].Id;
        if (next == current && _selected.Count == 1 && _selected.Contains(id)) return;

        _selected.Clear();
        _selected.Add(id);
        _lastIndex = next;
        UpdateStatusText();
        Reload();
        BringRowIntoView(AccountList, AccountsScroll, id);
    }

    void ToggleAccountCursor()
    {
        if (_lastIndex < 0 || _lastIndex >= _view.Count) return;
        long id = _view[_lastIndex].Id;
        if (!_selected.Remove(id)) _selected.Add(id);
        if (_selected.Count != 1)
        {
            if (_manageMode != null) _animateManageCollapse = true;
            _manageMode = null;
        }
        UpdateStatusText();
        Reload();
    }

    void MoveGameCursor(int delta)
    {
        if (_gameView.Count == 0) return;
        int current = _gameLastIndex;
        if (current < 0 || current >= _gameView.Count)
        {
            current = _gameAccountSelected.Count == 1
                ? _gameView.FindIndex(a => a.Id == _gameAccountSelected.First())
                : -1;
        }
        int next = current < 0
            ? (delta > 0 ? 0 : _gameView.Count - 1)
            : Math.Clamp(current + delta, 0, _gameView.Count - 1);
        long id = _gameView[next].Id;
        if (next == current && _gameAccountSelected.Count == 1 && _gameAccountSelected.Contains(id)) return;

        _gameAccountSelected.Clear();
        _gameAccountSelected.Add(id);
        _gameLastIndex = next;
        ReloadGameAccounts();
        BringRowIntoView(GameAccountList, GameTableScroll, id);
    }

    void ToggleGameCursor()
    {
        if (_gameLastIndex < 0 || _gameLastIndex >= _gameView.Count) return;
        long id = _gameView[_gameLastIndex].Id;
        if (!_gameAccountSelected.Remove(id)) _gameAccountSelected.Add(id);
        ReloadGameAccounts();
    }

    void ToggleFavorite(IEnumerable<long> ids)
    {
        var accounts = ids.Select(Vault.Find).Where(a => a != null).ToList();
        if (accounts.Count == 0) return;
        bool allFavorite = accounts.All(a => a.Favorite);
        foreach (var a in accounts) a.Favorite = !allFavorite;
        Vault.Save();
        Reload();
        if (_openGameId != null) ReloadGameAccounts();
    }

    /** Keeps the cursor row visible inside its list without animating on key repeats. */
    void BringRowIntoView(StackPanel list, ScrollViewer scroll, long id) =>
        DispatcherQueue.TryEnqueue(() =>
        {
            var row = list.Children.OfType<FrameworkElement>()
                .FirstOrDefault(c => c.Tag is long value && value == id);
            if (row == null || scroll.ViewportHeight <= 0 || row.ActualHeight <= 0) return;

            double top = row.TransformToVisual(list).TransformPoint(new Point(0, 0)).Y;
            double bottom = top + row.ActualHeight;
            double viewTop = scroll.VerticalOffset;
            double viewBottom = viewTop + scroll.ViewportHeight;
            const double pad = 6;
            if (top < viewTop + pad)
                scroll.ChangeView(null, Math.Max(0, top - pad), null, true);
            else if (bottom > viewBottom - pad)
                scroll.ChangeView(null, bottom - scroll.ViewportHeight + pad, null, true);
        });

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
            // cubic-bezier(0.25, 0.8, 0.25, 1) в‰€ EaseOutCubic.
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
                acc.ActivityGame = label;
                acc.ActivityPlaceId = pid ?? "";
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
                acc.ActivityGame = "";
                acc.ActivityPlaceId = "";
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
        await RefreshAccountAsync(acc);
    }

    /** Validates the cookie and re-fetches the avatar, from a button or the row menu. */
    async Task RefreshAccountAsync(AccountInfo acc)
    {
        Status(Strings.I.F("dash.checking", acc.Name), "busy");
        var v = await Task.Run(() => Roblox.ValidateCookie(acc.Cookie));
        acc.DataOk = v.ok;
        acc.LastUpdated = DateTime.Now.ToString("dd.MM.yyyy HH:mm");

        // Give the avatar a chance to refresh too (the user may have changed it).
        AvatarCatalog.Invalidate(acc);
        _avatarAttempted.Remove(acc.UserId);

        Vault.Save();
        Reload();
        if (_openGameId != null) ReloadGameAccounts();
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
        TagFilterButton.Visibility = Visibility.Visible;
        ApplyColumnVisibility();

        if (!enabled)
        {
            CloseTagFilter();
            _tagFilter.Clear();
            UpdateTagFilterButton();
            ExitGameSelection();
            CloseGameDetail();
            GamesPage.Visibility = Visibility.Collapsed;
            DashBody.Visibility = Visibility.Visible;
            StyleGameTabs();
            ApplyResponsiveLayout();
            Reload();
            return;
        }

        // Enabling the mode opens the games shelf first, as requested.
        if (!wasEnabled) ShowGamesPage();
        else StyleGameTabs();
        Reload();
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

        var all = Vault.Games ?? new List<GameEntry>();
        var query = (_gamesQuery ?? "").Trim();
        var games = string.IsNullOrEmpty(query)
            ? all
            : all.Where(g =>
                (g.Name ?? "").Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                (g.PlaceId ?? "").Contains(query, StringComparison.Ordinal)).ToList();

        // Drop selections for games that no longer exist.
        var alive = all.Select(g => g.PlaceId).ToHashSet();
        _gameSelected.RemoveWhere(id => !alive.Contains(id));

        GamesEmptyText.Text = Strings.I[all.Count == 0 ? "dash.gamesEmpty" : "dash.gamesNotFound"];
        GamesEmptyText.Visibility = games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        GamesGrid.Visibility = games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        UpdateGameSelectionUi();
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

        LayoutGameTiles();
        RepairGamesArt(games);
    }

    /** Turns the shelf into a multi-select list with a delete action. */
    void OnToggleGameSelection(object sender, RoutedEventArgs e)
    {
        _gamesSelectMode = !_gamesSelectMode;
        if (!_gamesSelectMode) _gameSelected.Clear();
        ReloadGames();
    }

    void ExitGameSelection()
    {
        if (!_gamesSelectMode && _gameSelected.Count == 0) return;
        _gamesSelectMode = false;
        _gameSelected.Clear();
    }

    void UpdateGameSelectionUi()
    {
        DeleteSelectedGamesButton.Visibility =
            _gamesSelectMode ? Visibility.Visible : Visibility.Collapsed;
        GameSelectionText.Visibility =
            _gamesSelectMode ? Visibility.Visible : Visibility.Collapsed;
        GameSelectionText.Text = Strings.I.F("dash.gameSelectCount", _gameSelected.Count);
        DeleteSelectedGamesButton.IsEnabled = _gameSelected.Count > 0;

        var icon = SelectGamesButton.Content as FontIcon;
        if (icon != null) icon.Glyph = _gamesSelectMode ? "\uE73E" : "\uE8B3";
        SelectGamesButton.Background = _gamesSelectMode
            ? new SolidColorBrush(Color.FromArgb(0xCC, AccentColor.R, AccentColor.G, AccentColor.B))
            : null;
        SelectGamesButton.Foreground = new SolidColorBrush(Colors.White);
        ToolTipService.SetToolTip(SelectGamesButton,
            Strings.I[_gamesSelectMode ? "dash.gameSelectDone" : "dash.gameSelectMode"]);
    }

    void ToggleGameSelected(string placeId)
    {
        if (!_gameSelected.Remove(placeId)) _gameSelected.Add(placeId);
        ReloadGames();
    }

    async void OnDeleteSelectedGames(object sender, RoutedEventArgs e)
    {
        if (_gameSelected.Count == 0) return;

        var games = (Vault.Games ?? new List<GameEntry>())
            .Where(g => _gameSelected.Contains(g.PlaceId)).ToList();
        if (games.Count == 0) return;

        var s = Strings.I;
        string names = string.Join(", ", games.Select(g => g.Name));
        var confirm = new ConfirmWindow(
            s["dash.gamesDeleteHeading"],
            s["dash.gamesDeleteHeading"],
            s.F("dash.gamesDeleteBody", names),
            s["dash.delete"],
            danger: true);

        if (!await confirm.ShowAsync()) return;

        foreach (var game in games) Vault.RemoveGame(game.PlaceId);
        _gameSelected.Clear();
        _gamesSelectMode = false;
        ReloadGames();
        Status(s.F("dash.gamesDeleted", games.Count), "success");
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
        bool picked = _gameSelected.Contains(game.PlaceId);
        bool selecting = _gamesSelectMode;

        var button = new Button
        {
            Padding = new Thickness(0),
            BorderThickness = new Thickness(picked ? 2 : 1),
            BorderBrush = picked ? new SolidColorBrush(AccentColor) : GameCardBorder,
            CornerRadius = new CornerRadius(14),
            Background = GameCardBg,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        button.Click += (_, _) =>
        {
            if (_gamesSelectMode) ToggleGameSelected(game.PlaceId);
            else OpenGameDetail(game.PlaceId);
        };
        AutomationProperties.SetAutomationId(button, "GameTile_" + game.PlaceId);
        ToolTipService.SetToolTip(button,
            _gamesSelectMode ? Strings.I["dash.gameSelectToggle"] : game.Name);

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

        // Custom game tag in the top-right corner; the checkbox uses the left.
        var tag = TagBadge.Create(game, withTooltip: false);
        tag.HorizontalAlignment = HorizontalAlignment.Right;
        tag.VerticalAlignment = VerticalAlignment.Top;
        tag.Margin = new Thickness(10);
        ToolTipService.SetToolTip(tag, game.Name);
        content.Children.Add(tag);

        // Mass-selection overlay: a checkbox in the corner of every card.
        if (selecting)
        {
            var check = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1.5),
                BorderBrush = picked
                    ? new SolidColorBrush(AccentColor)
                    : new SolidColorBrush(Color.FromArgb(0xFF, 0xBB, 0xBB, 0xBB)),
                Background = picked
                    ? new SolidColorBrush(AccentColor)
                    : new SolidColorBrush(Color.FromArgb(0xB3, 0, 0, 0)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(10),
                IsHitTestVisible = false,
            };
            if (picked)
            {
                check.Child = new FontIcon
                {
                    Glyph = "\uE73E",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Colors.White),
                };
            }
            content.Children.Add(check);
        }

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
        _gameAccountSelected.Clear();
        _gameLastIndex = -1;

        // The slot page replaces the shelf. Hiding the shelf keeps the animated
        // window background visible instead of covering it with an opaque layer.
        GamesHeader.Visibility = Visibility.Collapsed;
        GamesContent.Visibility = Visibility.Collapsed;

        GameDetailTitle.Text = game.Name;
        GameDetailId.Text = Strings.I.F("dash.gameId", game.PlaceId);
        GamePanelTitle.Text = game.Name;
        GamePanelId.Text = Strings.I.F("dash.gameId", game.PlaceId);
        GamePrivateLinkBox.Text = game.PrivateLink ?? "";
        GamePrivateLinkBox.SelectionStart = 0;
        SetPrivateEditing(false);

        var icon = GameCatalog.ArtPath(game.IconFile) ?? GameCatalog.ArtPath(game.BannerFile);
        bool hasArt = !string.IsNullOrEmpty(icon) && File.Exists(icon);
        GameIconImage.Source = hasArt ? new BitmapImage(new Uri(icon)) : null;
        GameIconImage.Visibility = hasArt ? Visibility.Visible : Visibility.Collapsed;
        GameIconPlaceholder.Visibility = hasArt ? Visibility.Collapsed : Visibility.Visible;

        GameDetailPage.Visibility = Visibility.Visible;
        ApplyGameColumnVisibility();
        UpdateGameSortIcons();
        ReloadGameAccounts();

        DispatcherQueue.TryEnqueue(() => GameTableBar.Attach(GameTableScroll));
    }

    void CloseGameDetail()
    {
        _openGameId = null;
        _gameAccountSelected.Clear();
        _gameLastIndex = -1;
        GameDetailPage.Visibility = Visibility.Collapsed;
        GamesHeader.Visibility = Visibility.Visible;
        GamesContent.Visibility = Visibility.Visible;
    }

    void OnCloseGameDetail(object sender, RoutedEventArgs e) => CloseGameDetail();

    /** The game account table uses the same fixed format as the main one. */
    void ApplyGameColumnVisibility()
    {
        ApplyFixedColumn(GameColAvatarWidth, GameColAvatar, true, 40);
        GameColAvatar.Visibility = Visibility.Visible;
        GameColNameWidth.Width = new GridLength(1, GridUnitType.Star);
        GameColStatusWidth.Width = new GridLength(0);
        GameColLastWidth.Width = new GridLength(0);
        GameColDataWidth.Width = new GridLength(0);
        GameColTagWidth.Width = new GridLength(0);
        GameHeaderStatus.Visibility = Visibility.Collapsed;
        GameHeaderLast.Visibility = Visibility.Collapsed;
        GameHeaderData.Visibility = Visibility.Collapsed;
        GameColTag.Visibility = Visibility.Collapsed;
        GameHeaderName.Visibility = Visibility.Visible;

        _gameSortColumn = "name";
        UpdateGameSortIcons();
    }

    void OnGameAccountSearchChanged(object sender, TextChangedEventArgs e)
    {
        _gameAccountQuery = GameAccountSearchBox.Text ?? "";
        ReloadGameAccounts();
    }

    void ReloadGameAccounts()
    {
        if (_openGameId == null) return;
        var game = Vault.FindGame(_openGameId);
        if (game == null) return;

        var accounts = Vault.AccountsForGame(game.PlaceId);
        var alive = accounts.Select(a => a.Id).ToHashSet();
        _gameAccountSelected.RemoveWhere(id => !alive.Contains(id));

        _gameView.Clear();
        _gameView.AddRange(BuildGameView(accounts));

        GameAccountList.Children.Clear();
        for (int i = 0; i < _gameView.Count; i++)
            GameAccountList.Children.Add(BuildGameRow(_gameView[i], i, game));
        GameAccountList.Children.Add(BuildSpacer());

        GameAccountsEmpty.Visibility = _gameView.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        GamePanelCount.Text = Strings.I.F("dash.gameAccountsCount", accounts.Count);

        UpdateGameControls();
        UpdateGameAccountDetails();
        EnsureAvatars(accounts);
    }

    List<AccountInfo> BuildGameView(List<AccountInfo> all)
    {
        var query = (_gameAccountQuery ?? "").Trim();
        var result = new List<AccountInfo>();

        if (!string.IsNullOrEmpty(query))
            all = all.Where(a => MatchesQuery(a, query)).ToList();

        result.AddRange(ApplyGameSort(all.Where(a => a.Favorite)));
        result.AddRange(ApplyGameSort(all.Where(a => !a.Favorite)));
        return result;
    }

    IEnumerable<AccountInfo> ApplyGameSort(IEnumerable<AccountInfo> source)
    {
        if (string.IsNullOrEmpty(_gameSortColumn)) return source;

        return _gameSortColumn switch
        {
            "name" => _gameSortDesc
                ? source.OrderByDescending(a => a.Name ?? "", StringComparer.CurrentCultureIgnoreCase)
                : source.OrderBy(a => a.Name ?? "", StringComparer.CurrentCultureIgnoreCase),
            "status" => _gameSortDesc
                ? source.OrderByDescending(a => a.Online).ThenBy(a => a.Name ?? "")
                : source.OrderBy(a => a.Online).ThenBy(a => a.Name ?? ""),
            "last" => _gameSortDesc
                ? source.OrderByDescending(LastOnlineKey).ThenBy(a => a.Name ?? "")
                : source.OrderBy(LastOnlineKey).ThenBy(a => a.Name ?? ""),
            "data" => _gameSortDesc
                ? source.OrderByDescending(a => a.DataOk).ThenBy(a => a.Name ?? "")
                : source.OrderBy(a => a.DataOk).ThenBy(a => a.Name ?? ""),
            _ => source,
        };
    }

    void OnGameSortName(object sender, TappedRoutedEventArgs e) { e.Handled = true; SetGameSort("name"); }
    void OnGameSortStatus(object sender, TappedRoutedEventArgs e) { e.Handled = true; SetGameSort("status"); }
    void OnGameSortLast(object sender, TappedRoutedEventArgs e) { e.Handled = true; SetGameSort("last"); }
    void OnGameSortData(object sender, TappedRoutedEventArgs e) { e.Handled = true; SetGameSort("data"); }

    void SetGameSort(string column)
    {
        if (_gameSortColumn == column)
        {
            _gameSortDesc = !_gameSortDesc;
        }
        else
        {
            _gameSortColumn = column;
            _gameSortDesc = column is "status" or "last" or "data";
        }
        UpdateGameSortIcons();
        ReloadGameAccounts();
    }

    void UpdateGameSortIcons()
    {
        var icons = new (string Column, FontIcon Icon)[]
        {
            ("name", GameSortNameIcon),
            ("status", GameSortStatusIcon),
            ("last", GameSortLastIcon),
            ("data", GameSortDataIcon),
        };
        foreach (var (column, icon) in icons)
        {
            if (icon == null) continue;
            bool active = _gameSortColumn == column;
            icon.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (active) icon.Glyph = _gameSortDesc ? "\uE70D" : "\uE70E";
        }
    }

    void OnToggleGameAll(object sender, TappedRoutedEventArgs e)
    {
        e.Handled = true;
        bool all = _gameView.Count > 0 && _gameView.All(a => _gameAccountSelected.Contains(a.Id));
        if (all)
        {
            foreach (var account in _gameView) _gameAccountSelected.Remove(account.Id);
        }
        else
        {
            foreach (var account in _gameView) _gameAccountSelected.Add(account.Id);
        }
        ReloadGameAccounts();
    }

    void OnGameRowTapped(long id, int index)
    {
        FocusSelf();
        bool additive = IsCtrlDown();
        bool range = IsShiftDown();

        if (additive)
        {
            if (!_gameAccountSelected.Remove(id)) _gameAccountSelected.Add(id);
            _gameLastIndex = index;
        }
        else if (range && _gameLastIndex >= 0)
        {
            int start = Math.Min(_gameLastIndex, index);
            int end = Math.Max(_gameLastIndex, index);
            _gameAccountSelected.Clear();
            for (int i = start; i <= end && i < _gameView.Count; i++)
                _gameAccountSelected.Add(_gameView[i].Id);
        }
        else if (_gameAccountSelected.Count == 1 && _gameAccountSelected.Contains(id))
        {
            _gameAccountSelected.Clear();
        }
        else
        {
            _gameAccountSelected.Clear();
            _gameAccountSelected.Add(id);
            _gameLastIndex = index;
        }
        ReloadGameAccounts();
    }

    void UpdateGameControls()
    {
        bool all = _gameView.Count > 0 && _gameView.All(a => _gameAccountSelected.Contains(a.Id));
        var accent = new SolidColorBrush(AccentColor);
        var plain = new SolidColorBrush(Color.FromArgb(0xFF, 0x44, 0x44, 0x44));

        GameHeaderCheck.BorderBrush = all ? accent : plain;
        GameHeaderCheck.Background = all ? accent : new SolidColorBrush(Colors.Transparent);
        GameHeaderCheck.Child = all
            ? new FontIcon
            {
                Glyph = "\uE73E",
                FontSize = 10,
                Foreground = new SolidColorBrush(Colors.White),
            }
            : null;

        GameUnbindButton.IsEnabled = _gameAccountSelected.Count > 0;
        bool canConnect = _gameAccountSelected.Count == 1;
        GameConnectButton.IsEnabled = canConnect;
        ToolTipService.SetToolTip(GameConnectButton,
            Strings.I[canConnect ? "dash.gameConnectHint" : "dash.gameConnectChoose"]);
    }

    FrameworkElement BuildGameRow(AccountInfo account, int index, GameEntry game)
    {
        bool selected = _gameAccountSelected.Contains(account.Id);
        var accent = new SolidColorBrush(AccentColor);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(1, GridUnitType.Star),
            MinWidth = MinNameWidth,
        });
        // Reserved slots for the optional columns stay at zero width; the
        // fixed format keeps only checkbox, avatar, username and favourite.
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });

        // Checkbox
        var box = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1.5),
            BorderBrush = selected ? accent : CheckBorder,
            Background = selected ? accent : new SolidColorBrush(Colors.Transparent),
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

        var avatar = BuildAccountAvatar(account);
        Grid.SetColumn(avatar, 1);
        grid.Children.Add(avatar);

        var name = BuildAccountNamePlain(account);
        Grid.SetColumn(name, 2);
        grid.Children.Add(name);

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
            ReloadGameAccounts();
        };
        Grid.SetColumn(star, 7);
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
            e.Handled = true;
            OnGameRowTapped(account.Id, index);
        };
        row.PointerEntered += (s, e) =>
        {
            if (!_gameAccountSelected.Contains(account.Id)) row.Background = RowHover;
        };
        row.PointerExited += (s, e) =>
        {
            if (_gameAccountSelected.Contains(account.Id)) return;
            row.Background = account.Favorite ? FavoriteBrush() : new SolidColorBrush(Colors.Transparent);
        };
        row.PointerReleased += (s, e) =>
        {
            var point = e.GetCurrentPoint(row);
            if (point.Properties.PointerUpdateKind !=
                Microsoft.UI.Input.PointerUpdateKind.RightButtonReleased) return;
            e.Handled = true;
            ShowAccountMenu(account, row, point.Position);
        };
        return row;
    }

    async void OnUnbindGameAccounts(object sender, RoutedEventArgs e)
    {
        if (_openGameId == null || _gameAccountSelected.Count == 0) return;
        var game = Vault.FindGame(_openGameId);
        if (game == null) return;

        var ids = _gameAccountSelected.ToArray();
        var names = ids.Select(id => Vault.Find(id)?.Name ?? "—").ToList();
        var s = Strings.I;
        var confirm = new ConfirmWindow(
            s["dash.gameUnbindHeading"],
            s["dash.gameUnbindHeading"],
            s.F("dash.gameUnbindBody", game.Name, string.Join(", ", names)),
            s["dash.gameUnbind"],
            danger: true);

        if (!await confirm.ShowAsync()) return;

        foreach (var id in ids) Vault.UntagAccount(id, game.PlaceId);
        _gameAccountSelected.Clear();
        _gameLastIndex = -1;
        ReloadGameAccounts();
        ReloadGames();
        Status(s.F("dash.gameUnbound", ids.Length), "success");
    }

    async void OnGameAddAccount(object sender, RoutedEventArgs e)
    {
        if (_openGameId == null) return;
        var game = Vault.FindGame(_openGameId);
        if (game == null) return;

        int total = 0;
        while (true)
        {
            var tagged = Vault.AccountsForGame(game.PlaceId).Select(a => a.Id).ToHashSet();
            var available = Vault.All().Where(a => !tagged.Contains(a.Id)).ToList();

            var picker = new AddGameAccountsWindow(available);
            var result = await picker.ShowAsync();

            // "Add new account" opens the ordinary add window, then reopens the
            // picker so the freshly added account can be bound right away.
            if (result.AddNew)
            {
                var account = await AddAccountInteractiveAsync();
                if (account == null) break;
                if (Vault.TagAccount(account.Id, game.PlaceId)) total++;
                continue;
            }

            foreach (var id in result.Ids)
                if (Vault.TagAccount(id, game.PlaceId)) total++;
            break;
        }

        if (total > 0) Status(Strings.I.F("dash.gameTaggedMany", total), "success");
        ReloadGameAccounts();
        ReloadGames();
    }

    /* ---------- private server ---------- */

    bool PrivateEditing => !GamePrivateLinkBox.IsReadOnly;

    void SetPrivateEditing(bool editing)
    {
        GamePrivateLinkBox.IsReadOnly = !editing;
        GamePrivateEditIcon.Glyph = editing ? "\uE73E" : "\uE70F";
        ToolTipService.SetToolTip(GamePrivateEditButton,
            Strings.I[editing ? "dash.gamePrivateSave" : "dash.gamePrivateEdit"]);

        if (!editing) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            GamePrivateLinkBox.Focus(FocusState.Programmatic);
            GamePrivateLinkBox.SelectAll();
        });
    }

    void UpdatePrivateLinkUi()
    {
        ToolTipService.SetToolTip(GamePrivateJoinButton, Strings.I["dash.gamePrivateJoin"]);
        ToolTipService.SetToolTip(GamePrivateInfo, Strings.I["dash.gamePrivateHint"]);
        if (GamePrivateEditIcon != null && !PrivateEditing)
            ToolTipService.SetToolTip(GamePrivateEditButton, Strings.I["dash.gamePrivateEdit"]);
    }

    void OnTogglePrivateLinkEdit(object sender, RoutedEventArgs e)
    {
        if (!PrivateEditing)
        {
            SetPrivateEditing(true);
            return;
        }
        SavePrivateLink(notify: true);
        SetPrivateEditing(false);
    }

    void OnPrivateLinkKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            SavePrivateLink(notify: true);
            SetPrivateEditing(false);
        }
        else if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            var game = _openGameId == null ? null : Vault.FindGame(_openGameId);
            GamePrivateLinkBox.Text = game?.PrivateLink ?? "";
            SetPrivateEditing(false);
        }
    }

    void OnPrivateLinkLostFocus(object sender, RoutedEventArgs e)
    {
        // Keep the edit state: the pencil click that caused this focus loss
        // still has to close the editor itself.
        if (PrivateEditing) SavePrivateLink(notify: false);
    }

    void SavePrivateLink(bool notify)
    {
        var game = _openGameId == null ? null : Vault.FindGame(_openGameId);
        if (game == null) return;
        var link = (GamePrivateLinkBox.Text ?? "").Trim();
        if (game.PrivateLink == link) return;
        game.PrivateLink = link;
        Vault.Save();
        if (notify) Status(Strings.I["dash.gamePrivateSaved"], "success");
    }

    async void OnJoinPrivate(object sender, RoutedEventArgs e)
    {
        var game = _openGameId == null ? null : Vault.FindGame(_openGameId);
        if (game == null) return;

        var link = (GamePrivateLinkBox.Text ?? "").Trim();
        if (link.Length == 0)
        {
            Status(Strings.I["dash.gamePrivateNeedLink"], "danger");
            SetPrivateEditing(true);
            return;
        }

        var code = GameCatalog.ParsePrivateCode(link);
        if (string.IsNullOrEmpty(code))
        {
            Status(Strings.I["dash.gamePrivateBadLink"], "danger");
            SetPrivateEditing(true);
            return;
        }

        var linkedPlace = GameCatalog.PlaceIdInLink(link);
        if (!string.IsNullOrEmpty(linkedPlace) && linkedPlace != game.PlaceId)
        {
            Status(Strings.I["dash.gamePrivateOtherGame"], "danger");
            return;
        }

        // Persist the link as soon as it is used.
        game.PrivateLink = link;
        Vault.Save();
        if (PrivateEditing) SetPrivateEditing(false);

        var account = _gameAccountSelected.Count == 1
            ? Vault.AccountsForGame(game.PlaceId).FirstOrDefault(a => a.Id == _gameAccountSelected.First())
            : null;
        if (account == null)
        {
            Status(Strings.I["dash.gameNeedAccount"], "danger");
            return;
        }

        try
        {
            Status(Strings.I.F("dash.gamePrivateJoining", account.Name, game.Name), "busy");
            await Task.Run(() =>
            {
                var delay = Math.Clamp(Vault.Settings.JoinDelayMs, 0, 30000);
                if (delay > 0) Thread.Sleep(delay);

                Roblox.Launch(account, game.PlaceId, code, null, homeMode: false);
                account.LastPlaceId = game.PlaceId;
                account.LastJobId = null;
                account.LastGameName = game.Name;
                account.ActivityGame = game.Name;
                account.ActivityPlaceId = game.PlaceId ?? "";
                account.LastOnline = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                Roblox.RegisterLaunch(account);
            });
            Status(Strings.I.F("dash.launching", account.Name, game.Name), "success");
            Reload();
            ReloadGameAccounts();
        }
        catch (Exception ex)
        {
            Status(Strings.I["dash.launchError"] + ex.Message, "danger");
        }
    }

    async void OnGameConnect(object sender, RoutedEventArgs e) => await ConnectGameAccountAsync();

    async Task ConnectGameAccountAsync()
    {
        var game = _openGameId == null ? null : Vault.FindGame(_openGameId);
        if (game == null) return;

        var accounts = Vault.AccountsForGame(game.PlaceId);
        var account = _gameAccountSelected.Count == 1
            ? accounts.FirstOrDefault(a => a.Id == _gameAccountSelected.First())
            : null;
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
                account.ActivityGame = game.Name;
                account.ActivityPlaceId = game.PlaceId ?? "";
                account.LastOnline = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                Roblox.RegisterLaunch(account);
            });
            Status(Strings.I.F("dash.launching", account.Name, game.Name), "success");
            Reload();
            ReloadGameAccounts();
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
