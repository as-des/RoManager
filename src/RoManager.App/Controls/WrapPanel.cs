using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace RoManager.App.Controls;

/**
 * Left-to-right panel that wraps to the next line when the next child does
 * not fit. Children keep their natural size; the spacing properties add the
 * gaps between them. Used for the account label chips in Settings so a long
 * list stays compact instead of one item per row.
 */
public sealed class WrapPanel : Panel
{
    public static readonly DependencyProperty HorizontalSpacingProperty =
        DependencyProperty.Register(nameof(HorizontalSpacing), typeof(double),
            typeof(WrapPanel), new PropertyMetadata(0.0, OnSpacingChanged));

    public static readonly DependencyProperty VerticalSpacingProperty =
        DependencyProperty.Register(nameof(VerticalSpacing), typeof(double),
            typeof(WrapPanel), new PropertyMetadata(0.0, OnSpacingChanged));

    public double HorizontalSpacing
    {
        get => (double)GetValue(HorizontalSpacingProperty);
        set => SetValue(HorizontalSpacingProperty, value);
    }

    public double VerticalSpacing
    {
        get => (double)GetValue(VerticalSpacingProperty);
        set => SetValue(VerticalSpacingProperty, value);
    }

    static void OnSpacingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is WrapPanel panel) panel.InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        bool bounded = IsBounded(availableSize.Width);
        double lineWidth = 0;
        double lineHeight = 0;
        double totalWidth = 0;
        double totalHeight = 0;

        foreach (var child in Children)
        {
            child.Measure(new Size(
                bounded ? availableSize.Width : double.PositiveInfinity,
                double.PositiveInfinity));
            var size = child.DesiredSize;

            if (lineWidth > 0 && bounded &&
                lineWidth + HorizontalSpacing + size.Width > availableSize.Width)
            {
                totalWidth = Math.Max(totalWidth, lineWidth);
                totalHeight += lineHeight + VerticalSpacing;
                lineWidth = size.Width;
                lineHeight = size.Height;
            }
            else
            {
                if (lineWidth > 0) lineWidth += HorizontalSpacing;
                lineWidth += size.Width;
                lineHeight = Math.Max(lineHeight, size.Height);
            }
        }

        totalWidth = Math.Max(totalWidth, lineWidth);
        totalHeight += lineHeight;

        return new Size(
            bounded ? Math.Min(totalWidth, availableSize.Width) : totalWidth,
            totalHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        bool bounded = IsBounded(finalSize.Width);
        double x = 0;
        double y = 0;
        double lineHeight = 0;

        foreach (var child in Children)
        {
            var size = child.DesiredSize;

            if (x > 0 && bounded && x + HorizontalSpacing + size.Width > finalSize.Width)
            {
                x = 0;
                y += lineHeight + VerticalSpacing;
                lineHeight = 0;
            }

            if (x > 0) x += HorizontalSpacing;
            child.Arrange(new Rect(x, y, size.Width, size.Height));
            x += size.Width;
            lineHeight = Math.Max(lineHeight, size.Height);
        }

        return finalSize;
    }

    static bool IsBounded(double width) =>
        !double.IsNaN(width) && !double.IsInfinity(width);
}
