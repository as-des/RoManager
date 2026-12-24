using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using RoManager.App.Controls;
using RoManager.App.Localization;
using RoManager.App.Views;
using RoManager.Core;
using Windows.Graphics;
using Windows.System;
using Windows.UI;

namespace RoManager.App;

public sealed partial class MainWindow : Window
{
    LandingView _landing;
    WizardView _wizard;
    DashboardView _dashboard;
    SettingsWindow _settings;
    FrameworkElement _noticeAnchor;

    public static IntPtr Handle { get; private set; }

    public MainWindow()
    {
        InitializeComponent();
        Title = "RoManager";
        Handle = WinRT.Interop.WindowNative.GetWindowHandle(this);

        if (AppWindow is { } appWindow)
        {
            appWindow.Resize(new SizeInt32(1000, 680));
            var iconPath = Path.Combine(AppContext.BaseDirectory, "app.ico");
            if (File.Exists(iconPath)) appWindow.SetIcon(iconPath);
        }

        WindowChrome.ApplyDark(this);
        WindowChrome.SetMinSize(this, 860, 560);
        ApplyLanguage();
        ShowLanding();

        // Owned windows are destroyed with their owner, but guard anyway:
        // otherwise Settings or Add account could outlive the main window.
        Closed += (_, _) =>
        {
            try { _settings?.Close(); } catch { }
            try { _dashboard?.CloseDialogs(); } catch { }
        };

        // Esc closes the changelog.
        Root.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape && ChangelogOverlay.Visibility == Visibility.Visible)
            {
                CloseChangelog();
                e.Handled = true;
            }
        };

        // Dashboard hotkeys are handled on preview so focused text boxes and
        // buttons do not swallow them before the dashboard sees the key.
        Root.PreviewKeyDown += (_, e) =>
        {
            if (ChangelogOverlay.Visibility == Visibility.Visible) return;
            if (ContentHost.Content is DashboardView dashboard) dashboard.HandleKey(e);
        };

        ChangelogBar.Attach(ChangelogScroll);
        Root.SizeChanged += (_, _) => UpdateNoticeInset();
        UpdateNoticeInset();

        // Animated background: GPU (HLSL) with a fallback to the CPU port of the 2.1.0 GLSL.
        Backdrop.Loaded += (_, _) =>
        {
            BackgroundShader.Attach(Backdrop, BackdropGpu);
            Scrim.Visibility = ShaderConfig.Current.Enabled ? Visibility.Visible : Visibility.Collapsed;
        };
        ShaderConfig.Changed += () => DispatcherQueue.TryEnqueue(() =>
            Scrim.Visibility = ShaderConfig.Current.Enabled ? Visibility.Visible : Visibility.Collapsed);

        // Do not burn CPU while the window is minimised or inactive.
        Activated += (_, e) => BackgroundShader.SetActive(
            e.WindowActivationState != WindowActivationState.Deactivated);

        UiEvents.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLanguage);
        CoreHost.Status = (text, kind) => DispatcherQueue.TryEnqueue(() => SetStatus(text, kind));
        CoreHost.AccountsChanged = () => DispatcherQueue.TryEnqueue(() => _dashboard?.Reload());

#if DEBUG
        // Test hooks for UI screenshots (as in 2.1.0): ROM_TEST_SCREEN=settings|wizard|create|dashboard
        var testScreen = Environment.GetEnvironmentVariable("ROM_TEST_SCREEN");
        if (!string.IsNullOrEmpty(testScreen))
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (testScreen == "settings") OpenSettings();
                else if (testScreen == "wizard") OnStartRequested(true);
                else if (testScreen == "create") OnStartRequested(false);
            });
        }

        // ROM_TEST_UNLOCK_KEY=<path to key.json> + ROM_TEST_UNLOCK_PHRASE/PIN:
        // unlock the vault without manual input (Debug only; values are never logged).
        var testKey = Environment.GetEnvironmentVariable("ROM_TEST_UNLOCK_KEY");
        if (!string.IsNullOrEmpty(testKey))
        {
            DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    var json = await File.ReadAllTextAsync(testKey);
                    var phrase = Environment.GetEnvironmentVariable("ROM_TEST_UNLOCK_PHRASE");
                    var pin = Environment.GetEnvironmentVariable("ROM_TEST_UNLOCK_PIN");
                    var (ok, msg) = await Task.Run(() => Vault.TryUnlock(json, phrase, pin));
                    if (ok) OnSignedIn();
                    else SetStatus(msg, "danger");
                }
                catch (Exception ex)
                {
                    App.Dump("TestUnlock", ex);
                }
            });
        }
#endif

        // Auto sign-in: a saved session opens without entering the key manually.
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ROM_TEST_UNLOCK_KEY")))
            DispatcherQueue.TryEnqueue(async () => await RestoreSavedSession());
    }

    /** Unlock the vault with a saved session (key file + phrase + PIN). */
    async Task RestoreSavedSession()
    {
        if (!SessionStore.HasCredentials) return;
        if (!SessionStore.TryRestore(out var key, out var phrase, out var pin)) return;

        SetStatus(Strings.I["session.restoring"], "busy");
        try
        {
            var (ok, msg) = await Task.Run(() => Vault.TryUnlock(key, phrase, pin));
            if (!ok)
            {
                SessionStore.ClearCredentials();
                SetStatus(msg, "danger");
                return;
            }

            await Task.Run(() =>
            {
                Roblox.RestartTimers();
                Roblox.ApplyMultiInstance();
            });
            OnSignedIn();
        }
        catch (Exception ex)
        {
            App.Dump("RestoreSession", ex);
            SetStatus(Strings.I["err.unexpected"] + ex.Message, "danger");
        }
    }

    public void ApplyLanguage()
    {
        Title = Loc.T("RoManager", "RoManager");
        StatusRight.Text = "v" + Version();
        _landing?.ApplyLanguage();
        _wizard?.ApplyLanguage();
        _dashboard?.ApplyLanguage();
        ChangelogTitle.Text = Strings.I["changelog.title"];
        ChangelogBackText.Text = Strings.I["common.back"];
        if (ChangelogOverlay.Visibility == Visibility.Visible) BuildChangelog();
        ToolTipService.SetToolTip(HeaderSettings, Strings.I["landing.settings"]);
        if (StatusText.Text == null || StatusText.Text.Length == 0 || _statusIsIdle)
            SetStatus(Strings.I["dash.ready"], "idle");
    }

    static string Version() => AppInfo.Version;

    /* ---------- navigation ---------- */

    /**
     * Notifications must not cover the top-right settings/sign-out buttons.
     * Their right margin is measured up to the left edge of the settings
     * button of the current view.
     */
    void UpdateNoticeInset()
    {
        FrameworkElement anchor = ReferenceEquals(ContentHost.Content, _dashboard) && _dashboard != null
            ? _dashboard.SettingsAnchor
            : AuthTopBar.Visibility == Visibility.Visible ? HeaderSettings : null;

        if (!ReferenceEquals(anchor, _noticeAnchor))
        {
            if (_noticeAnchor != null)
            {
                _noticeAnchor.SizeChanged -= OnNoticeAnchorSizeChanged;
                _noticeAnchor.Loaded -= OnNoticeAnchorLoaded;
            }
            _noticeAnchor = anchor;
            if (_noticeAnchor != null)
            {
                _noticeAnchor.SizeChanged += OnNoticeAnchorSizeChanged;
                _noticeAnchor.Loaded += OnNoticeAnchorLoaded;
            }
        }

        double right = 28;
        double top = 18;
        if (anchor != null && anchor.ActualWidth > 0 && Root.ActualWidth > 0)
        {
            try
            {
                var origin = anchor.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point(0, 0));
                right = Math.Max(12, Root.ActualWidth - origin.X + 12);
                // Centre the 36 px notice card on the header buttons.
                top = Math.Max(8, origin.Y + (anchor.ActualHeight - 36) / 2);
            }
            catch { }
        }
        Notices.Margin = new Thickness(28, top, right, 0);
    }

    void OnNoticeAnchorSizeChanged(object sender, SizeChangedEventArgs e) => UpdateNoticeInset();

    void OnNoticeAnchorLoaded(object sender, RoutedEventArgs e) => UpdateNoticeInset();

    public void ShowLanding()
    {
        _landing ??= new LandingView();
        _landing.StartRequested -= OnStartRequested;
        _landing.StartRequested += OnStartRequested;
        _landing.ApplyLanguage();
        ContentHost.Content = _landing;
        AuthTopBar.Visibility = Visibility.Visible;
        StatusBar.Visibility = Visibility.Collapsed;
        UpdateNoticeInset();
    }

    void OnStartRequested(bool haveAccess)
    {
        _wizard ??= new WizardView();
        _wizard.Completed -= OnSignedIn;
        _wizard.Completed += OnSignedIn;
        _wizard.CancelRequested -= ShowLanding;
        _wizard.CancelRequested += ShowLanding;
        _wizard.Restart(haveAccess);
        ContentHost.Content = _wizard;
        AuthTopBar.Visibility = Visibility.Collapsed;
        StatusBar.Visibility = Visibility.Collapsed;
        UpdateNoticeInset();
    }

    void OnSignedIn()
    {
        _dashboard ??= new DashboardView();
        _dashboard.LogoutRequested -= OnLogout;
        _dashboard.LogoutRequested += OnLogout;
        _dashboard.SettingsRequested -= OpenSettings;
        _dashboard.SettingsRequested += OpenSettings;
        _dashboard.ApplyLanguage();
        _dashboard.Reload();
        ContentHost.Content = _dashboard;
        AuthTopBar.Visibility = Visibility.Collapsed;
        StatusBar.Visibility = Visibility.Visible;
        SetStatus(Strings.I["dash.ready"], "idle");
        _settings?.RefreshSession();
        UpdateNoticeInset();
    }

    void OnLogout()
    {
        try { CoreHost.Session?.Clear(); } catch { }
        // Signing out forgets the saved session; otherwise the next launch
        // would open it automatically again.
        SessionStore.ClearCredentials();
        ShowLanding();
        SetStatus(Strings.I["status.sessionClosed"], "idle");
        _settings?.RefreshSession();
    }

    void OnOpenSettings(object sender, RoutedEventArgs e) => OpenSettings();

    public void OpenSettings()
    {
        if (_settings != null)
        {
            _settings.Activate();
            return;
        }
        _settings = new SettingsWindow();
        _settings.Closed += (_, _) =>
        {
            _settings = null;
            // Settings may have changed the session (Multi Roblox, for example), so refresh the state.
            ApplyLanguage();
        };
        _settings.Activate();
    }

    /* ---------- changelog ---------- */

    void OnOpenChangelog(object sender, RoutedEventArgs e) => OpenChangelog();

    public void OpenChangelog()
    {
        BuildChangelog();
        ChangelogOverlay.Visibility = Visibility.Visible;
    }

    void CloseChangelog() => ChangelogOverlay.Visibility = Visibility.Collapsed;

    void OnCloseChangelog(object sender, RoutedEventArgs e) => CloseChangelog();

    void OnChangelogBackdropTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) =>
        CloseChangelog();

    void OnChangelogModalTapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e) =>
        e.Handled = true;

    /** Changelog content: versions, dates and entries in the current language. */
    void BuildChangelog()
    {
        ChangelogBody.Children.Clear();
        bool en = Loc.IsEnglish;

        for (int i = 0; i < ChangelogData.Entries.Length; i++)
        {
            var entry = ChangelogData.Entries[i];

            var section = new StackPanel { Spacing = 14 };

            var head = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                VerticalAlignment = VerticalAlignment.Center,
            };
            head.Children.Add(new TextBlock
            {
                Text = "v" + entry.Version,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)),
                FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["AppFont"],
                FontSize = 21,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
            });
            head.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 3, 9, 4),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = en ? entry.DateEn : entry.DateRu,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x9A, 0xA2, 0xB2)),
                    FontSize = 12.5,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            });
            section.Children.Add(head);

            var list = new StackPanel { Spacing = 11 };
            foreach (var change in en ? entry.ChangesEn : entry.ChangesRu)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                row.Children.Add(new TextBlock
                {
                    Text = "—",
                    Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x7A, 0x82, 0x90)),
                    FontSize = 14.5,
                    Margin = new Thickness(0, 0, 9, 0),
                });

                var body = new TextBlock
                {
                    Text = change,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xC8, 0xCE, 0xDA)),
                    FontSize = 14.5,
                    LineHeight = 24,
                    TextWrapping = TextWrapping.Wrap,
                };
                Grid.SetColumn(body, 1);
                row.Children.Add(body);

                list.Children.Add(row);
            }
            section.Children.Add(list);

            if (i == 0)
            {
                ChangelogBody.Children.Add(section);
            }
            else
            {
                ChangelogBody.Children.Add(new Border
                {
                    Margin = new Thickness(0, 26, 0, 0),
                    Padding = new Thickness(0, 22, 0, 0),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    Child = section,
                });
            }
        }
    }

    /* ---------- status ---------- */

    bool _statusIsIdle = true;
    DispatcherTimer _statusTimer;

    public void SetStatus(string text, string kind)
    {
        StatusText.Text = text ?? "";
        _statusIsIdle = kind is null or "idle";
        var brush = kind switch
        {
            "success" => (Brush)Application.Current.Resources["AppSuccess"],
            "danger" => (Brush)Application.Current.Resources["AppDanger"],
            "busy" => (Brush)Application.Current.Resources["AppPrimary"],
            _ => new SolidColorBrush(Color.FromArgb(0xFF, 0x55, 0x55, 0x55)),
        };
        StatusDot.Fill = brush;
        StatusText.Foreground = kind is null or "idle"
            ? new SolidColorBrush(Color.FromArgb(0xFF, 0x77, 0x77, 0x77))
            : new SolidColorBrush(Color.FromArgb(0xFF, 0xAA, 0xAA, 0xAA));

        // success/danger are also shown as a card on top, as in 2.1.0.
        if (kind is "success" or "danger")
            Notices.Notify(text, kind);

        ScheduleStatusReset(text, kind);
    }

    /** After a delay the status returns to "Ready" (App.tsx). */
    void ScheduleStatusReset(string text, string kind)
    {
        _statusTimer?.Stop();
        _statusTimer = null;

        string ready = Strings.I["dash.ready"];
        TimeSpan? delay = kind switch
        {
            "success" => TimeSpan.FromMilliseconds(2500),
            "idle" when text != ready => TimeSpan.FromMilliseconds(3000),
            _ => null,
        };
        if (delay == null) return;

        _statusTimer = new DispatcherTimer { Interval = delay.Value };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer?.Stop();
            _statusTimer = null;
            SetStatus(ready, "idle");
        };
        _statusTimer.Start();
    }
}
