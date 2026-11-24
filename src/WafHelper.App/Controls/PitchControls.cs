using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using WafHelper.App.ViewModels;

namespace WafHelper.App.Controls;

/// <summary>Draws a vertical football pitch (own goal at the bottom).</summary>
public sealed class PitchBackground : Control
{
    private static readonly IBrush StripeA = new SolidColorBrush(Color.Parse("#1F6B3A"));
    private static readonly IBrush StripeB = new SolidColorBrush(Color.Parse("#237541"));
    private static readonly Pen Line = new(new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)), 2);

    public override void Render(DrawingContext ctx)
    {
        var b = new Rect(Bounds.Size);
        if (b.Width < 10 || b.Height < 10) return;

        const int stripes = 12;
        var sh = b.Height / stripes;
        for (var i = 0; i < stripes; i++)
            ctx.FillRectangle(i % 2 == 0 ? StripeA : StripeB, new Rect(0, i * sh, b.Width, sh + 1));

        var m = 10.0;
        var f = b.Deflate(m);
        ctx.DrawRectangle(null, Line, f, 6, 6);
        ctx.DrawLine(Line, new Point(f.Left, f.Center.Y), new Point(f.Right, f.Center.Y));
        var r = f.Width * 0.12;
        ctx.DrawEllipse(null, Line, f.Center, r, r);
        ctx.DrawEllipse(Line.Brush, null, f.Center, 3, 3);

        foreach (var top in new[] { true, false })
        {
            var y = top ? f.Top : f.Bottom;
            var dir = top ? 1 : -1;
            var boxW = f.Width * 0.56; var boxH = f.Height * 0.15;
            var smallW = f.Width * 0.26; var smallH = f.Height * 0.055;
            ctx.DrawRectangle(null, Line, Normalize(new Rect(f.Center.X - boxW / 2, y, boxW, dir * boxH)));
            ctx.DrawRectangle(null, Line, Normalize(new Rect(f.Center.X - smallW / 2, y, smallW, dir * smallH)));
            ctx.DrawEllipse(Line.Brush, null, new Point(f.Center.X, y + dir * boxH * 0.7), 2.5, 2.5);
            var goalW = f.Width * 0.12;
            ctx.DrawRectangle(null, Line, Normalize(new Rect(f.Center.X - goalW / 2, y, goalW, -dir * 6)));
        }
    }

    private static Rect Normalize(Rect r) => new(
        Math.Min(r.X, r.X + r.Width), Math.Min(r.Y, r.Y + r.Height), Math.Abs(r.Width), Math.Abs(r.Height));
}

/// <summary>
/// Places each child at the relative position given by its DataContext (<see cref="IPitchItem"/>):
/// X 0..1 from left to right, Y 0..1 from the opponent's goal to the own goal. Children are centred on that point.
/// </summary>
public sealed class PitchPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var c in Children) c.Measure(Size.Infinity);
        return new Size(
            double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width,
            double.IsInfinity(availableSize.Height) ? 600 : availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        const double margin = 10;
        var w = finalSize.Width - 2 * margin;
        var h = finalSize.Height - 2 * margin;
        foreach (var c in Children)
        {
            var item = c.DataContext as IPitchItem;
            var x = margin + (item?.X ?? 0.5) * w;
            var y = margin + (item?.Y ?? 0.5) * h;
            var s = c.DesiredSize;
            var left = Math.Clamp(x - s.Width / 2, 0, Math.Max(0, finalSize.Width - s.Width));
            var top = Math.Clamp(y - s.Height / 2, 0, Math.Max(0, finalSize.Height - s.Height));
            c.Arrange(new Rect(left, top, s.Width, s.Height));
        }
        return finalSize;
    }
}
