using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace RoManager.App.Controls;

/**
 * Thin draggable divider on the right edge of a table column header.
 * Raises Dragged with the horizontal delta in pixels; the table turns that
 * into a change of the column's star weight.
 */
public sealed class ColumnGrip : Grid
{
    readonly Border _line;
    bool _dragging;
    double _lastX;

    static readonly Brush IdleBrush =
        new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
    static readonly Brush HoverBrush =
        new SolidColorBrush(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF));

    public event Action<double> Dragged;
    public event Action DragFinished;

    public ColumnGrip()
    {
        Width = 8;
        Background = new SolidColorBrush(Colors.Transparent);
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Stretch;
        Margin = new Thickness(0, 0, -2, 0);
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);

        _line = new Border
        {
            Width = 1,
            Background = IdleBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 6, 0, 6),
        };
        Children.Add(_line);

        PointerEntered += (_, _) => _line.Background = HoverBrush;
        PointerExited += (_, _) =>
        {
            if (!_dragging) _line.Background = IdleBrush;
        };

        PointerPressed += OnPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        PointerCaptureLost += OnCaptureLost;
    }

    void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging = true;
        _lastX = e.GetCurrentPoint(null).Position.X;
        _line.Background = HoverBrush;
        CapturePointer(e.Pointer);
        e.Handled = true;
    }

    void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        double x = e.GetCurrentPoint(null).Position.X;
        double delta = x - _lastX;
        if (Math.Abs(delta) < 0.01) return;
        _lastX = x;
        Dragged?.Invoke(delta);
        e.Handled = true;
    }

    void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleasePointerCapture(e.Pointer);
        e.Handled = true;
        DragFinished?.Invoke();
    }

    void OnCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        DragFinished?.Invoke();
    }
}
