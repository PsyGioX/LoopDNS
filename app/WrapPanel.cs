// © PsyGioX | LoopDNS | https://github.com/PsyGioX/LoopDNS
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
namespace LoopDNS;

/// Переносит элементы на новую строку, когда окно узкое.
public sealed partial class WrapPanel : Panel
{
    public double HorizontalSpacing { get; set; } = 8;
    public double VerticalSpacing { get; set; } = 8;

    protected override Size MeasureOverride(Size available)
    {
        foreach (var c in Children) c.Measure(new Size(available.Width, double.PositiveInfinity));
        return Layout(available.Width, false);
    }

    protected override Size ArrangeOverride(Size final)
    {
        Layout(final.Width, true);
        return final;
    }

    Size Layout(double width, bool arrange)
    {
        double x = 0, y = 0, row = 0, max = 0;
        var line = new List<UIElement>();
        void Flush()
        {
            if (arrange)
            {
                double left = 0;
                foreach (var c in line)
                {
                    var d = c.DesiredSize;
                    // элементы разной высоты выравниваются по низу строки
                    c.Arrange(new Rect(left, y + row - d.Height, d.Width, d.Height));
                    left += d.Width + HorizontalSpacing;
                }
            }
            line.Clear();
        }
        foreach (var c in Children)
        {
            if (c.Visibility == Visibility.Collapsed) continue;
            var d = c.DesiredSize;
            if (x > 0 && x + d.Width > width)
            {
                Flush();
                y += row + VerticalSpacing;
                x = row = 0;
            }
            line.Add(c);
            max = Math.Max(max, x + d.Width);
            x += d.Width + HorizontalSpacing;
            row = Math.Max(row, d.Height);
        }
        Flush();
        return new Size(max, y + row);
    }
}
