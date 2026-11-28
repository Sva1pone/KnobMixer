using System.Windows.Media;

namespace KnobMixer.Controls;

public sealed class NavigationIcon : Control
{
    public string Kind { get; set; } = "home";
    protected override void OnRender(DrawingContext context)
    {
        context.PushTransform(new ScaleTransform(ActualWidth / 20, ActualHeight / 20));
        var pen = new Pen(Foreground, 1.35) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (Kind == "home") context.DrawGeometry(null, pen, Geometry.Parse("M2,9 L10,2 18,9 18,18 12,18 12,12 8,12 8,18 2,18 Z"));
        else if (Kind == "control")
        {
            for (var i = 0; i < 3; i++)
            {
                var y = 4 + i * 6; var x = i == 1 ? 13 : 7;
                context.DrawLine(pen, new(2, y), new(x - 2.5, y)); context.DrawLine(pen, new(x + 2.5, y), new(18, y));
                context.DrawEllipse(null, pen, new(x, y), 2.5, 2.5);
            }
        }
        else if (Kind == "overlay")
        {
            context.DrawRoundedRectangle(null, pen, new(2, 4, 16, 12), 2, 2); context.DrawLine(pen, new(2, 8), new(18, 8));
        }
        else
        {
            context.DrawEllipse(null, pen, new(10, 10), 5.5, 5.5); context.DrawEllipse(null, pen, new(10, 10), 2, 2);
            for (var i = 0; i < 8; i++)
            {
                var angle = i * Math.PI / 4;
                context.DrawLine(pen, new(10 + 5.5 * Math.Cos(angle), 10 + 5.5 * Math.Sin(angle)), new(10 + 8 * Math.Cos(angle), 10 + 8 * Math.Sin(angle)));
            }
        }
        context.Pop();
    }
}
