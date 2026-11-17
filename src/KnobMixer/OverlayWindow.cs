using System.Windows.Media;
using System.Windows.Threading;
using KnobMixer.Services;

namespace KnobMixer;

public sealed class OverlayWindow : Window
{
    private readonly TextBlock title;
    private readonly TextBlock level;
    private readonly TextBlock names;
    private readonly ProgressBar progress;
    private readonly Button choose;
    private readonly DispatcherTimer timer;
    public event Action? ChooseRequested;

    public OverlayWindow()
    {
        Width = 360; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
        AllowsTransparency = true; Background = Brushes.Transparent;
        var border = new Border { CornerRadius = new(16), Padding = new(22, 18, 22, 18), BorderThickness = new(1) };
        border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush"); border.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        var panel = new StackPanel();
        var heading = new DockPanel();
        level = new TextBlock { FontSize = 25, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(level, Dock.Right); heading.Children.Add(level);
        title = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 0, 10, 0) };
        heading.Children.Add(title); panel.Children.Add(heading);
        names = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxHeight = 54, Margin = new(0, 10, 0, 12) };
        names.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); panel.Children.Add(names);
        progress = new ProgressBar { Height = 5, Maximum = 100 };
        progress.SetResourceReference(ProgressBar.ForegroundProperty, "AccentBrush"); panel.Children.Add(progress);
        choose = new Button { Content = "Выбрать приложения", Margin = new(0, 14, 0, 0) };
        choose.Click += (_, _) => { Hide(); ChooseRequested?.Invoke(); }; panel.Children.Add(choose);
        border.Child = panel; Content = border;
        timer = new() { Interval = TimeSpan.FromSeconds(2.5) }; timer.Tick += (_, _) => { timer.Stop(); Hide(); };
        MouseEnter += (_, _) => timer.Stop(); MouseLeave += (_, _) => timer.Start();
    }

    public void Display(Feedback feedback)
    {
        title.Text = feedback.Label;
        level.Text = feedback.Result.Volume is null ? "—" : feedback.Result.Muted ? "Mute" : $"{Math.Round(feedback.Result.Volume.Value * 100)}%";
        names.Text = feedback.Result.ApplicationNames is { Count: > 0 } applications ? string.Join(", ", applications) : feedback.Result.Message;
        progress.Value = (feedback.Result.Volume ?? 0) * 100;
        choose.Visibility = feedback.Result.Changed ? Visibility.Collapsed : Visibility.Visible;
        Show(); UpdateLayout();
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 24; Top = area.Bottom - ActualHeight - 24;
        timer.Stop(); timer.Start();
    }
}
