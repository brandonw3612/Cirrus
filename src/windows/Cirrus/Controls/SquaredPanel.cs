using Windows.Foundation;
using Microsoft.UI.Xaml.Controls;

namespace Cirrus.Controls;

public partial class SquaredPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var minEdge = Math.Min(availableSize.Width, availableSize.Height);
        var child = Children.Count > 0 ? Children[0] : null;

        if (double.IsFinite(minEdge))
        {
            Size size = new(minEdge, minEdge);
            child?.Measure(size);
            return size;
        }

        // Unconstrained in both directions (for example an auto or infinite item width in a wrap grid):
        // a desired size must be finite, so square the child's own size instead.
        if (child is null) return new Size(0, 0);
        child.Measure(availableSize);
        var edge = Math.Max(child.DesiredSize.Width, child.DesiredSize.Height);
        return new Size(edge, edge);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count == 0) return finalSize;
        var x = (finalSize.Width - Children[0].DesiredSize.Width) * 0.5d;
        var y = (finalSize.Height - Children[0].DesiredSize.Height) * 0.5d;
        Children[0].Arrange(new Rect(x, y, Children[0].DesiredSize.Width, Children[0].DesiredSize.Height));
        return finalSize;
    }
}
