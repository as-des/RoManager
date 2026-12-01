using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace RoManager.App;

/**
 * Generic standalone confirmation window. Games-mode actions (mass game
 * deletion, unbinding accounts) ask for confirmation here instead of drawing
 * a dialog over the dashboard, so the animated background stays untouched.
 */
public sealed partial class ConfirmWindow : Window
{
    const int Width = 470;
    const int Height = 300;

    readonly TaskCompletionSource<bool> _result =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    bool _done;

    public ConfirmWindow(string title, string heading, string body,
                         string confirmText, bool danger = false)
    {
        InitializeComponent();
        FontScale.Apply(Content as DependencyObject);

        Title = title;
        HeadingText.Text = heading;
        BodyText.Text = body;
        ConfirmButton.Content = confirmText;
        ConfirmButton.Style = (Style)Application.Current.Resources[
            danger ? "AppDangerButton" : "AppPrimaryButton"];
        CancelButton.Content = Strings.I["common.cancel"];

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

        Closed += (_, _) => Finish(false);
    }

    /** true when confirmed; false on cancel or close. */
    public Task<bool> ShowAsync()
    {
        Activate();
        return _result.Task;
    }

    void Finish(bool confirmed)
    {
        if (_done) return;
        _done = true;
        _result.TrySetResult(confirmed);
    }

    void OnConfirm(object sender, RoutedEventArgs e)
    {
        Finish(true);
        Close();
    }

    void OnCancel(object sender, RoutedEventArgs e) => Close();
}
