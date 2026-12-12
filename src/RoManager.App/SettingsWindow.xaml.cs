using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RoManager.Core;
using Windows.Graphics;
using Windows.UI;

namespace RoManager.App;

/**
 * Full Settings window: two tabs (General and Miscellaneous) using the app
 * styles (custom checkboxes, fields, tabs and buttons instead of stock WinUI
 * controls). Interface and background are available before sign-in; Roblox
 * sections are visible but disabled with an "Available after sign-in" hint.
 */
public sealed partial class SettingsWindow : Window
{
    static readonly Regex Hex = new("^#[0-9a-fA-F]{6}$");
    static readonly SolidColorBrush TabActiveBg = new(Color.FromArgb(0xFF, 0x1A, 0x1D, 0x24));
    static readonly SolidColorBrush TabActiveFg = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush TabIdleFg = new(Color.FromArgb(0xFF, 0xAA, 0xAA, 0xAA));

    bool _unlocked;
    bool _loadingColumns;

    public SettingsWindow()
    {
        InitializeComponent();
        Title = Strings.I["settings.title"];
        if (AppWindow is { } appWindow)
        {
            appWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"));
        }
        FitWindow();
        WindowChrome.ApplyDark(this);
        // Owned by the main window, so Settings closes with it.
        WindowChrome.SetOwner(this, App.Window);
        SettingsBar.Attach(SettingsScroll);

        LoadShaderSettings();
        LoadSettings();
        ApplyLanguage();
        RefreshLockState();
        SetTab("general");

#if DEBUG
        // Test hook for UI screenshots: ROM_TEST_SETTINGS_TAB=general|misc.
        var testTab = Environment.GetEnvironmentVariable("ROM_TEST_SETTINGS_TAB");
        if (!string.IsNullOrEmpty(testTab)) SetTab(testTab);
#endif

        // The language switch inside Settings must refresh immediately,
        // not only after reopening the window.
        UiEvents.LanguageChanged += OnLanguageChanged;
        Closed += (_, _) => UiEvents.LanguageChanged -= OnLanguageChanged;
    }

    void OnLanguageChanged() => DispatcherQueue.TryEnqueue(ApplyLanguage);

    /* ---------- tabs ---------- */

    void OnTabGeneral(object sender, RoutedEventArgs e) => SetTab("general");
    void OnTabMisc(object sender, RoutedEventArgs e) => SetTab("misc");

    void SetTab(string tab)
    {
        GeneralPane.Visibility = tab == "general" ? Visibility.Visible : Visibility.Collapsed;
        MiscPane.Visibility = tab == "misc" ? Visibility.Visible : Visibility.Collapsed;

        StyleTab(GeneralTab, tab == "general");
        StyleTab(MiscTab, tab == "misc");
    }

    static void StyleTab(Button button, bool active)
    {
        button.Background = active ? TabActiveBg : null;
        button.Foreground = active ? TabActiveFg : TabIdleFg;
    }

    /**
     * Fixed settings window size, clamped to the work area so the right
     * column and the tabs stay usable on small screens.
     */
    void FitWindow()
    {
        if (AppWindow is not { } appWindow) return;

        int width = 536;
        int height = 679;

        try
        {
            var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            width = Math.Min(width, Math.Max(400, area.Width - 80));
            height = Math.Min(height, Math.Max(420, area.Height - 80));
        }
        catch { }

        appWindow.Resize(new SizeInt32(width, height));
    }

    /* ---------- language ---------- */

    public void ApplyLanguage()
    {
        var s = Strings.I;
        Title = s["settings.title"];

        GeneralTab.Content = s["settings.tabs.general"];
        MiscTab.Content = s["settings.tabs.misc"];

        InterfaceTitle.Text = s["settings.interface"].ToUpperInvariant();
        LanguageLabel.Text = s["settings.language"];
        AccentLabel.Text = s["settings.accent"];
        AccentHint.Text = s["settings.accentHint"];

        ColumnsTitle.Text = s["settings.columns"].ToUpperInvariant();
        ShowStatusColumnCheck.Content = s["settings.colStatus"];
        ShowActivityColumnCheck.Content = s["settings.colActivity"];
        ShowLastColumnCheck.Content = s["settings.colLast"];
        ShowDataColumnCheck.Content = s["settings.colData"];
        ShowAvatarColumnCheck.Content = s["settings.colAvatar"];
        ColumnsHint.Text = s["settings.columnsHint"];

        LabelsTitle.Text = s["settings.labelsTitle"].ToUpperInvariant();
        LabelsHint.Text = s["settings.labelsHint"];
        LabelInput.PlaceholderText = s["settings.labelPlaceholder"];
        LabelAddText.Text = s["settings.labelAdd"];
        RebuildLabels();

        ManagerSessionTitle.Text = s["settings.managerSession"].ToUpperInvariant();
        SaveSessionCheck.Content = s["settings.saveSession"];
        SessionDaysLabel.Text = s["settings.sessionDays"];
        SessionHint.Text = s["settings.sessionHint"];
        ForgetSessionButton.Content = s["settings.forgetSession"];
        UpdateSessionControls();

        BackgroundTitle.Text = s["settings.background"].ToUpperInvariant();
        ShaderEnabledCheck.Content = s["settings.animatedBg"];
        WaveColorsLabel.Text = s["settings.waveColors"];
        Wave1Label.Text = s["settings.wave1"];
        Wave2Label.Text = s["settings.wave2"];
        Wave3Label.Text = s["settings.wave3"];
        SpeedLabel.Text = s["settings.speed"];
        SpeedHint.Text = s.F("settings.speedHint", ShaderConfig.SpeedMin.ToString("0.00"), ShaderConfig.SpeedMax.ToString("0.00"));
        BlurLabel.Text = s["settings.blur"];
        BlurHint.Text = s["settings.blurHint"];

        LockBannerText.Text = s["settings.locked"];

        SessionTitle.Text = s["settings.session"].ToUpperInvariant();
        AutoCookieCheck.Content = s["settings.autoCookie"];
        RefreshLabel.Text = s["settings.refreshInterval"];
        DelayLabel.Text = s["settings.launchDelay"];
        ClosePrevCheck.Content = s["settings.closePrev"];

        MultiTitle.Text = s["settings.multiTitle"].ToUpperInvariant();
        MultiCheck.Content = s["settings.multiLabel"];
        MultiHint.Text = s["settings.multiHint"];

        GamesTitle.Text = s["settings.gamesTitle"].ToUpperInvariant();
        GameModeCheck.Content = s["settings.gameMode"];
        GameModeHint.Text = s["settings.gameModeHint"];

        PresenceTitle.Text = s["settings.presence"].ToUpperInvariant();
        PresenceCheck.Content = s["settings.showPresence"];
        PresenceRateLabel.Text = s["settings.updateSec"];

        FpsTitle.Text = "FPS";
        UnlockFpsCheck.Content = s["settings.unlockFps"];
        MaxFpsLabel.Text = s["settings.maxFps"];

        BrowserTitle.Text = s["settings.browser"].ToUpperInvariant();
        BundledCheck.Content = s["settings.bundled"];
        BundledHint.Text = s["settings.bundledHint"];
        AppliedHint.Text = s["settings.appliedHint"];

        DebugTitle.Text = s["settings.devTools"].ToUpperInvariant();
        DevLogCheck.Content = s["settings.devLog"];
        DevLogHint.Text = s["settings.devLogHint"];

        AboutTitle.Text = s["settings.about"].ToUpperInvariant();
        AboutDescription.Text = s["settings.aboutDesc"];
        GitHubButtonText.Text = s["settings.github"];
        CheckUpdatesText.Text = s["settings.checkUpdates"];
        UpdateNowText.Text = s["settings.updateButton"];
        VersionLabel.Text = s["settings.version"];
        LicenseLabel.Text = s["settings.license"];
        LicenseValue.Text = "MIT";
        DataFolderLabel.Text = s["settings.dataFolder"];
        VersionValue.Text = AppInfo.Version;
        DataFolderValue.Text = AppContext.BaseDirectory;

        SaveButton.Content = s["common.save"];
        CancelButton.Content = s["common.cancel"];
        SaveStatus.Text = "";

        LangSwitch.ApplyLanguage();
        SetTab(GeneralPane.Visibility == Visibility.Visible ? "general" : "misc");
    }

    /* ---------- About ---------- */

    const string RepoUrl = AppInfo.RepoUrl;

    UpdateRelease _pendingUpdate;

    async void OnOpenGitHub(object sender, RoutedEventArgs e)
    {
        try { await Windows.System.Launcher.LaunchUriAsync(new Uri(RepoUrl)); }
        catch (Exception ex) { App.Dump("OpenGitHub", ex); }
    }

    async void OnCheckUpdates(object sender, RoutedEventArgs e)
    {
        var s = Strings.I;
        CheckUpdatesButton.IsEnabled = false;
        UpdateNowButton.Visibility = Visibility.Collapsed;
        _pendingUpdate = null;
        UpdateStatus.Text = s["settings.updateChecking"];

        try
        {
            var release = await Updater.FindLatestAsync();
            var local = Updater.ParseVersion(AppInfo.Version);

            if (release == null)
            {
                UpdateStatus.Text = s["settings.updateNoReleases"];
            }
            else if (local != null && release.Version > local)
            {
                _pendingUpdate = release;
                UpdateStatus.Text = s.F("settings.updateAvailable", release.Tag);
                UpdateNowButton.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateStatus.Text = s["settings.updateUpToDate"];
            }
        }
        catch (Exception ex)
        {
            App.Dump("CheckUpdates", ex);
            UpdateStatus.Text = s["settings.updateFailed"];
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    async void OnInstallUpdate(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate == null) return;

        var s = Strings.I;
        CheckUpdatesButton.IsEnabled = false;
        UpdateNowButton.IsEnabled = false;

        try
        {
            var progress = new Progress<string>(text => UpdateStatus.Text = text);
            await Updater.InstallAsync(_pendingUpdate, progress);

            UpdateStatus.Text = s["settings.updateRestarting"];
            await Task.Delay(900);
            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            App.Dump("InstallUpdate", ex);
            UpdateStatus.Text = s["settings.updateInstallFailed"] + ex.Message;
            CheckUpdatesButton.IsEnabled = true;
            UpdateNowButton.IsEnabled = true;
        }
    }

    /* ---------- access state ---------- */

    public void RefreshLockState()
    {
        _unlocked = CoreHost.Session?.Ready == true;

        LockBanner.Visibility = _unlocked ? Visibility.Collapsed : Visibility.Visible;

        // Interface and background settings are always available; Roblox sections need sign-in.
        foreach (var section in new UIElement[] { SessionSection, MultiSection, GamesSection, LabelsSection, PresenceSection, FpsSection, BrowserSection, DebugSection })
        {
            section.Opacity = _unlocked ? 1 : 0.45;
            section.IsHitTestVisible = _unlocked;
        }
        SaveButton.IsEnabled = true;
    }

    /** The session opened or closed while Settings was already open. */
    public void RefreshSession()
    {
        LoadSettings();
        RefreshLockState();
    }

    /* ---------- background ---------- */

    void LoadShaderSettings()
    {
        var sh = ShaderConfig.Current;
        ShaderEnabledCheck.IsChecked = sh.Enabled;
        Color1Box.Text = sh.Color1;
        Color2Box.Text = sh.Color2;
        Color3Box.Text = sh.Color3;
        SpeedSlider.Value = sh.Speed;
        SpeedValue.Text = sh.Speed.ToString("0.00") + "×";

        var ap = AppearanceConfig.Current;
        AccentBox.Text = ap.Accent;
        BlurSlider.Value = ap.Blur;
        BlurValue.Text = ((int)Math.Round(ap.Blur)).ToString();
        UpdateSwatches();
    }

    void OnColorChanged(object sender, TextChangedEventArgs e) => UpdateSwatches();

    void OnAccentChanged(object sender, TextChangedEventArgs e) => UpdateSwatches();

    bool _syncingColor;

    void UpdateSwatches()
    {
        Color1SwatchFill.Background = Swatch(Color1Box.Text);
        Color2SwatchFill.Background = Swatch(Color2Box.Text);
        Color3SwatchFill.Background = Swatch(Color3Box.Text);
        if (AccentSwatchFill != null) AccentSwatchFill.Background = Swatch(AccentBox.Text);
    }

    static Brush Swatch(string hex) =>
        Hex.IsMatch(hex ?? "") ? new SolidColorBrush(ColorFromHex(hex)) : new SolidColorBrush(Color.FromArgb(0xFF, 0x33, 0x33, 0x33));

    /* ---------- colour palette ---------- */

    void OnPickColor1(object sender, RoutedEventArgs e) => ShowPicker(Color1Swatch);
    void OnPickColor2(object sender, RoutedEventArgs e) => ShowPicker(Color2Swatch);
    void OnPickColor3(object sender, RoutedEventArgs e) => ShowPicker(Color3Swatch);
    void OnPickAccent(object sender, RoutedEventArgs e) => ShowPicker(AccentSwatch);

    static void ShowPicker(Button button)
    {
        // The flyout lives on the button; show it explicitly so the click works
        // regardless of the custom button template.
        if (button.Flyout is Flyout flyout && !flyout.IsOpen)
            flyout.ShowAt(button);
    }

    void OnColor1FlyoutOpened(object sender, object e) => SyncPicker(Color1Picker, Color1Box);
    void OnColor2FlyoutOpened(object sender, object e) => SyncPicker(Color2Picker, Color2Box);
    void OnColor3FlyoutOpened(object sender, object e) => SyncPicker(Color3Picker, Color3Box);
    void OnAccentFlyoutOpened(object sender, object e) => SyncPicker(AccentPicker, AccentBox);

    void OnColor1PickerChanged(ColorPicker sender, ColorChangedEventArgs args) =>
        PickerChanged(Color1Box, args.NewColor);
    void OnColor2PickerChanged(ColorPicker sender, ColorChangedEventArgs args) =>
        PickerChanged(Color2Box, args.NewColor);
    void OnColor3PickerChanged(ColorPicker sender, ColorChangedEventArgs args) =>
        PickerChanged(Color3Box, args.NewColor);
    void OnAccentPickerChanged(ColorPicker sender, ColorChangedEventArgs args) =>
        PickerChanged(AccentBox, args.NewColor);

    void SyncPicker(ColorPicker picker, TextBox box)
    {
        if (!Hex.IsMatch(box.Text ?? "")) return;
        _syncingColor = true;
        picker.Color = ColorFromHex(box.Text);
        _syncingColor = false;
    }

    void PickerChanged(TextBox box, Color color)
    {
        if (_syncingColor) return;
        var hex = $"#{color.R:x2}{color.G:x2}{color.B:x2}";
        if (!string.Equals(box.Text, hex, StringComparison.OrdinalIgnoreCase))
            box.Text = hex;
    }

    void OnSpeedChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (SpeedValue == null) return;
        SpeedValue.Text = SpeedSlider.Value.ToString("0.00") + "×";
    }

    void OnBlurChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (BlurValue == null) return;
        BlurValue.Text = ((int)Math.Round(BlurSlider.Value)).ToString();
    }

    /* ---------- values ---------- */

    void LoadSettings()
    {
        try
        {
            var session = SessionStore.Current;
            SaveSessionCheck.IsChecked = session.Enabled;
            SessionDaysBox.Text = session.Days.ToString();
            UpdateSessionControls();

            var s = Vault.Settings;
            AutoCookieCheck.IsChecked = s.AutoCookieRefresh;
            RefreshBox.Text = s.AutoRecheckMin.ToString();
            DelayBox.Text = s.JoinDelayMs.ToString();
            ClosePrevCheck.IsChecked = s.AutoCloseLast;
            MultiCheck.IsChecked = s.MultiInstance;
            PresenceCheck.IsChecked = s.SharePresence;
            PresenceRateBox.Text = s.PresenceRateSec.ToString();
            UnlockFpsCheck.IsChecked = s.UnlockFps;
            MaxFpsBox.Text = s.MaxFps.ToString();
            BundledCheck.IsChecked = s.UseBundledChrome;
            DevLogCheck.IsChecked = s.DevLogMode;
        }
        catch (Exception ex)
        {
            App.Dump("LoadSettings", ex);
        }

        LoadColumnSettings();
    }

    void LoadColumnSettings()
    {
        _loadingColumns = true;
        ShowStatusColumnCheck.IsChecked = DashboardPrefs.ShowStatus;
        ShowActivityColumnCheck.IsChecked = DashboardPrefs.ShowActivity;
        ShowLastColumnCheck.IsChecked = DashboardPrefs.ShowLast;
        ShowDataColumnCheck.IsChecked = DashboardPrefs.ShowData;
        ShowAvatarColumnCheck.IsChecked = DashboardPrefs.ShowAvatar;
        GameModeCheck.IsChecked = DashboardPrefs.GameMode;
        _loadingColumns = false;
    }

    /** Column visibility and the games mode apply immediately and survive a restart. */
    void OnColumnToggled(object sender, RoutedEventArgs e)
    {
        if (_loadingColumns) return;
        DashboardPrefs.Save(
            ShowStatusColumnCheck.IsChecked == true,
            ShowActivityColumnCheck.IsChecked == true,
            ShowLastColumnCheck.IsChecked == true,
            ShowDataColumnCheck.IsChecked == true,
            ShowAvatarColumnCheck.IsChecked == true,
            GameModeCheck.IsChecked == true);
    }

    void OnGameModeToggled(object sender, RoutedEventArgs e)
    {
        if (_loadingColumns) return;
        DashboardPrefs.Save(
            ShowStatusColumnCheck.IsChecked == true,
            ShowActivityColumnCheck.IsChecked == true,
            ShowLastColumnCheck.IsChecked == true,
            ShowDataColumnCheck.IsChecked == true,
            ShowAvatarColumnCheck.IsChecked == true,
            GameModeCheck.IsChecked == true);
    }

    /* ---------- account labels ---------- */

    void RebuildLabels()
    {
        if (LabelsList == null) return;
        LabelsList.Children.Clear();
        if (LabelsScroll != null && LabelsScroll.IsLoaded)
            LabelsScroll.ChangeView(null, 0, null, true);

        var labels = Vault.Labels;
        if (labels.Count == 0)
        {
            LabelsList.Children.Add(new TextBlock
            {
                Text = Strings.I["dash.labelNone"],
                Style = (Style)Application.Current.Resources["AppRowHint"],
            });
            return;
        }

        foreach (var label in labels.ToList())
            LabelsList.Children.Add(BuildLabelRow(label));
    }

    FrameworkElement BuildLabelRow(string label)
    {
        var text = new TextBlock
        {
            Text = "#" + label,
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xE6, 0xEE, 0xFF)),
            VerticalAlignment = VerticalAlignment.Center,
        };

        var remove = new Button
        {
            Style = (Style)Application.Current.Resources["AppOverlayButton"],
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Content = new FontIcon
            {
                Glyph = "\uE74D",
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xB0, 0x6A, 0x6A)),
            },
        };
        ToolTipService.SetToolTip(remove, Strings.I["settings.labelRemove"]);
        remove.Click += (_, _) =>
        {
            Vault.RemoveLabel(label);
            LabelStatus.Text = "";
            RebuildLabels();
        };

        var inner = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
        };
        inner.Children.Add(text);
        inner.Children.Add(remove);

        return new Border
        {
            Height = 30,
            Padding = new Thickness(10, 0, 3, 0),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0x2E, Appearance.AccentColor.R,
                Appearance.AccentColor.G, Appearance.AccentColor.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, Appearance.AccentColor.R,
                Appearance.AccentColor.G, Appearance.AccentColor.B)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = inner,
        };
    }

    void OnLabelKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        AddLabelFromInput();
    }

    void OnAddLabel(object sender, RoutedEventArgs e) => AddLabelFromInput();

    void AddLabelFromInput()
    {
        var s = Strings.I;
        var raw = (LabelInput.Text ?? "").Trim();
        var clean = raw.TrimStart('#').Trim();
        var normalized = Vault.NormalizeLabel(raw);

        if (normalized.Length == 0 || clean.Length > Vault.LabelMaxLength ||
            normalized != clean)
        {
            LabelStatus.Text = s["settings.labelBad"];
            return;
        }
        if (Vault.Labels.Any(l => string.Equals(l, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            LabelStatus.Text = s["settings.labelExists"];
            return;
        }

        Vault.AddLabel(normalized, out _);
        LabelInput.Text = "";
        LabelStatus.Text = "";
        RebuildLabels();
    }

    static int IntFromText(TextBox box, int fallback)
    {
        var text = (box.Text ?? "").Trim();
        return int.TryParse(text, out var value) ? value : fallback;
    }

    /* ---------- session saving ---------- */

    void OnSaveSessionToggled(object sender, RoutedEventArgs e) => UpdateSessionControls();

    void UpdateSessionControls()
    {
        if (SessionDaysBox == null || ForgetSessionButton == null) return;
        bool enabled = SaveSessionCheck.IsChecked == true;
        SessionDaysBox.IsEnabled = enabled;
        SessionDaysBox.Opacity = enabled ? 1 : 0.45;
        SessionDaysLabel.Opacity = enabled ? 1 : 0.45;
        ForgetSessionButton.Visibility = SessionStore.HasCredentials
            ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnForgetSession(object sender, RoutedEventArgs e)
    {
        SessionStore.ClearCredentials();
        UpdateSessionControls();
        SaveStatus.Text = Strings.I["status.sessionForgotten"];
        CoreHost.PushStatus(Strings.I["status.sessionForgotten"], "success");
    }

    async void OnSave(object sender, RoutedEventArgs e)
    {
        if (!Hex.IsMatch(Color1Box.Text) || !Hex.IsMatch(Color2Box.Text) || !Hex.IsMatch(Color3Box.Text) ||
            !Hex.IsMatch(AccentBox.Text))
        {
            SaveStatus.Text = Strings.I["settings.badColor"];
            return;
        }

        try
        {
            // "Remember session" is stored outside the vault: the setting must be
            // visible before sign-in, while the save is still encrypted.
            bool remember = SaveSessionCheck.IsChecked == true;
            int days = Math.Clamp(IntFromText(SessionDaysBox, SessionStore.Current.Days),
                SessionStore.MinDays, SessionStore.MaxDays);
            SessionStore.Configure(remember, days);
            if (!remember)
                SessionStore.ClearCredentials();
            else if (_unlocked && CoreHost.Session is { } session)
                SessionStore.SaveSession(Vault.GetKeyFileContent(), session.Phrase, session.Pin,
                    SessionStore.Current.KeyFileName);
            UpdateSessionControls();

            if (_unlocked)
            {
                var s = Vault.Settings;
                s.AutoCookieRefresh = AutoCookieCheck.IsChecked == true;
                s.AutoRecheckMin = Math.Clamp(IntFromText(RefreshBox, s.AutoRecheckMin), 1, 240);
                s.JoinDelayMs = Math.Clamp(IntFromText(DelayBox, s.JoinDelayMs), 0, 60000);
                s.AutoCloseLast = ClosePrevCheck.IsChecked == true;
                s.MultiInstance = MultiCheck.IsChecked == true;
                s.SharePresence = PresenceCheck.IsChecked == true;
                s.PresenceRateSec = Math.Clamp(IntFromText(PresenceRateBox, s.PresenceRateSec), 10, 600);
                s.UnlockFps = UnlockFpsCheck.IsChecked == true;
                s.MaxFps = Math.Clamp(IntFromText(MaxFpsBox, s.MaxFps), 30, 1000);
                s.UseBundledChrome = BundledCheck.IsChecked == true;
                s.DevLogMode = DevLogCheck.IsChecked == true;

                Vault.Save();
                await Task.Run(() => Roblox.ApplyMultiInstance());
            }

            // The background is stored separately (shader.json) and is available before sign-in.
            ShaderConfig.Save(new ShaderSettings
            {
                Enabled = ShaderEnabledCheck.IsChecked == true,
                Color1 = Color1Box.Text,
                Color2 = Color2Box.Text,
                Color3 = Color3Box.Text,
                Speed = SpeedSlider.Value,
                // The renderer is set manually in shader.json, so do not reset it.
                Renderer = ShaderConfig.Current.Renderer,
            });

            // Accent and blur live in appearance.json and apply immediately
            // (AppearanceConfig.Changed → Appearance.Apply).
            AppearanceConfig.Save(new AppearanceSettings
            {
                Accent = AccentBox.Text,
                Blur = BlurSlider.Value,
            });
            UiEvents.RaiseAppearanceChanged();

            SaveStatus.Text = Strings.I["status.settingsSaved"];
            CoreHost.PushStatus(Strings.I["status.settingsSaved"], "success");
            UiEvents.RaiseSettingsSaved();

            // As in 2.1.0, the window closes 600 ms after saving.
            var timer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(600);
            timer.Tick += (_, _) => { timer.Stop(); Close(); };
            timer.Start();
        }
        catch (Exception ex)
        {
            App.Dump("SaveSettings", ex);
            SaveStatus.Text = Strings.I["err.unexpected"] + ex.Message;
            CoreHost.PushStatus(Strings.I["err.unexpected"] + ex.Message, "danger");
        }
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close();

    static Color ColorFromHex(string hex) => Color.FromArgb(
        0xFF,
        Convert.ToByte(hex.Substring(1, 2), 16),
        Convert.ToByte(hex.Substring(3, 2), 16),
        Convert.ToByte(hex.Substring(5, 2), 16));
}
