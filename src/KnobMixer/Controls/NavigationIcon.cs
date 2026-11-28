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
        else if (Kind == "rotate") context.DrawGeometry(null, pen, Geometry.Parse("M17,7 A7,7 0 1 0 17,13 M17,2 L17,7 12,7"));
        else if (Kind == "press")
        {
            context.DrawGeometry(null, pen, Geometry.Parse("M6,17 L3,12 Q3,10 5,11 L8,13 8,4 Q8,2 10,3 L10,10 Q12,8 13,10 Q15,9 16,11 L17,14 15,18 8,18 Z"));
        }
        else if (Kind is "speaker" or "muted")
        {
            context.DrawGeometry(null, pen, Geometry.Parse("M2,7 L6,7 11,3 11,17 6,13 2,13 Z"));
            if (Kind == "muted") context.DrawGeometry(null, pen, Geometry.Parse("M14,7 L19,13 M19,7 L14,13"));
            else context.DrawGeometry(null, pen, Geometry.Parse("M14,6 Q19,10 14,14 M16,3 Q23,10 16,17"));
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
