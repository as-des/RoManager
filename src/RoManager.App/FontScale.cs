using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using RoManager.Core;

namespace RoManager.App;

/**
 * Applies the global font multiplier from appearance.json to the logical tree.
 *
 * Sizes are captured once per element and then multiplied, so repeated applies
 * (changing the slider, rebuilding the account table) never compound. Children
 * are visited first, before their parent changes the inherited size.
 */
static class FontScale
{
    static readonly ConditionalWeakTable<FrameworkElement, StrongBox<double>> Bases = new();

    /** Current multiplier, already validated by AppearanceConfig. */
    public static double Current
    {
        get
        {
            double scale = AppearanceConfig.Current.FontScale;
            return double.IsFinite(scale) && scale > 0 ? scale : 1.0;
        }
    }

    public static void Apply(DependencyObject root)
    {
        if (root == null) return;
        ApplyNode(root, AppearanceConfig.Current.FontScale);
    }

    static void ApplyNode(DependencyObject node, double factor)
    {
        foreach (var child in Children(node))
            ApplyNode(child, factor);

        if (node is not FrameworkElement element) return;
        if (!TryGetSize(element, out double current)) return;

        if (!Bases.TryGetValue(element, out var box))
        {
            double baseSize = current;
            if (!(baseSize > 0) || double.IsNaN(baseSize)) baseSize = 14;
            box = new StrongBox<double>(baseSize);
            Bases.Add(element, box);
        }

        SetSize(element, box.Value * factor);
    }

    static IEnumerable<DependencyObject> Children(DependencyObject node)
    {
        switch (node)
        {
            case Panel panel:
                foreach (var child in panel.Children) yield return child;
                break;
            case Border border when border.Child != null:
                yield return border.Child;
                break;
            case ScrollViewer scroll when scroll.Content is DependencyObject scrollContent:
                yield return scrollContent;
                break;
            case ContentControl control when control.Content is DependencyObject controlContent:
                yield return controlContent;
                break;
            case ContentPresenter presenter when presenter.Content is DependencyObject presenterContent:
                yield return presenterContent;
                break;
            case Popup popup when popup.Child != null:
                yield return popup.Child;
                break;
        }
    }

    static bool TryGetSize(FrameworkElement element, out double size)
    {
        switch (element)
        {
            case TextBlock text:
                size = text.FontSize;
                return true;
            case RichTextBlock rich:
                size = rich.FontSize;
                return true;
            case Control control:
                size = control.FontSize;
                return true;
            default:
                size = 0;
                return false;
        }
    }

    static void SetSize(FrameworkElement element, double size)
    {
        switch (element)
        {
            case TextBlock text:
                text.FontSize = size;
                break;
            case RichTextBlock rich:
                rich.FontSize = size;
                break;
            case Control control:
                control.FontSize = size;
                break;
        }
    }
}
