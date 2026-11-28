using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KnobMixer.Controls;
using KnobMixer.Services;

namespace KnobMixer;

public sealed class OverlayWindow : Window
{
    private static readonly Brush White = new SolidColorBrush(Color.FromRgb(244, 249, 251));
    private static readonly Brush Secondary = new SolidColorBrush(Color.FromRgb(159, 178, 191));
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(91, 227, 188));
    private readonly Border card;
    private readonly DispatcherTimer timer;
    private readonly TranslateTransform offset = new();
    private readonly ScaleTransform scale = new(1, 1);
    private readonly VolumeRing ring = new() { Width = 78, Height = 78 };
    private readonly ApplicationIcons icons = new();
    private int generation;
    private bool closing;
    private bool closed;
    private bool selecting;
    private MediaFeedback? deferredMedia;
    public bool AnimationsEnabled { get; set; } = true;
    private bool Animate => AnimationsEnabled && SystemParameters.ClientAreaAnimation;
    public event Action? ChooseRequested;

    public OverlayWindow()
    {
        Width = 376; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
        AllowsTransparency = true; Background = Brushes.Transparent;
        var transforms = new TransformGroup(); transforms.Children.Add(scale); transforms.Children.Add(offset);
        card = new Border { Margin = new(16), CornerRadius = new(22), Padding = new(20, 17, 20, 17),
            Background = new SolidColorBrush(Color.FromArgb(247, 16, 24, 32)), BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
            BorderThickness = new(1), RenderTransform = transforms, RenderTransformOrigin = new(.5, .5),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Opacity = .3, Color = Colors.Black } };
        Content = card;
        timer = new() { Interval = TimeSpan.FromSeconds(1.65) };
        timer.Tick += (_, _) => FadeOut();
        MouseEnter += (_, _) => timer.Stop(); MouseLeave += (_, _) => { if (!selecting) timer.Start(); };
        Closed += (_, _) => { closed = true; generation++; timer.Stop(); };
    }

    public void Display(Feedback feedback)
    {
        if (closed || selecting) return;
        Width = 376;
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new(78) }); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        DetachRing(); grid.Children.Add(ring);
        ring.SetLevel(feedback.Result.Volume ?? 0, feedback.Result.Muted, Animate);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(18, 0, 0, 0) };
        Grid.SetColumn(stack, 1); grid.Children.Add(stack);
        stack.Children.Add(Label(feedback.Label, 12, Secondary));
        var action = !feedback.Result.Changed ? "Регулировка недоступна" : feedback.Kind switch
        {
            AudioFeedbackKind.Muted => "Звук выключен",
            AudioFeedbackKind.Restored => "Звук возвращён",
            AudioFeedbackKind.Ducked => "Приглушение",
            _ => feedback.Result.Muted ? "Звук выключен" : "Громкость"
        };
        stack.Children.Add(Label(action, 17, White, FontWeights.SemiBold, new(0, 5, 0, 0)));
        if (!feedback.Result.Changed)
        {
            var reason = Label(feedback.Result.Message, 11, Secondary, margin: new(0, 5, 0, 0));
            reason.TextWrapping = TextWrapping.Wrap; stack.Children.Add(reason);
            var choose = new Button { Content = "Выбрать приложения", Padding = new(8, 5, 8, 5), MinHeight = 28, Margin = new(0, 10, 0, 0), FontSize = 11 };
            choose.Click += (_, _) => { Hide(); ChooseRequested?.Invoke(); }; stack.Children.Add(choose);
        }
        card.Child = grid; Present(feedback.Result.Changed ? 1.65 : 3.2);
    }

    public void DisplayMedia(MediaFeedback feedback)
    {
        if (closed) return;
        if (selecting) { deferredMedia = feedback; return; }
        Width = 468;
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new(76) }); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var artwork = DecodeArtwork(feedback.Current?.Artwork);
        var cover = new Border { Width = 76, Height = 76, CornerRadius = new(13), Background = new SolidColorBrush(Color.FromRgb(31, 48, 58)), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top };
        cover.Child = artwork is null ? new TextBlock { Text = "♪", FontSize = 36, Foreground = Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            : new Image { Source = artwork, Stretch = Stretch.UniformToFill, Clip = new RectangleGeometry(new Rect(0, 0, 76, 76), 13, 13) };
        grid.Children.Add(cover);
        var details = new StackPanel { Margin = new(18, 0, 0, 0) }; Grid.SetColumn(details, 1); grid.Children.Add(details);
        details.Children.Add(Label(feedback.Message, 11, Accent, FontWeights.SemiBold));
        var song = feedback.Current;
        var title = Label(song?.Title ?? "Яндекс Музыка", 17, White, FontWeights.SemiBold, new(0, 6, 0, 0));
        title.ToolTip = song?.Title; details.Children.Add(title);
        if (!string.IsNullOrWhiteSpace(song?.Artist)) details.Children.Add(Label(song.Artist, 12, Secondary, margin: new(0, 4, 0, 0)));
        if (feedback.TrackChanged && feedback.Previous is { } previous)
        {
            var from = Label("Было: " + previous.Title, 11, Secondary, margin: new(0, 11, 0, 0));
            from.ToolTip = previous.Title + " — " + previous.Artist; details.Children.Add(from);
        }
        else if (!feedback.Success) details.Children.Add(Label("Другие приложения не затронуты", 11, Secondary, margin: new(0, 9, 0, 0)));
        card.Child = grid;
        if (Animate)
        {
            var slide = new TranslateTransform(); details.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(feedback.Command == MediaCommand.Previous ? -10 : 10, 0, TimeSpan.FromMilliseconds(210)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            details.BeginAnimation(OpacityProperty, new DoubleAnimation(.15, 1, TimeSpan.FromMilliseconds(180)));
        }
        Present(3.5);
    }

    public void DisplaySelection(ApplicationSelection selection)
    {
        if (closed) return;
        selecting = !selection.Committed;
        Width = 420;
        var panel = new StackPanel();
        var modifier = selection.Modifier == ShortcutModifiers.Control ? "Ctrl" : selection.Modifier == ShortcutModifiers.Alt ? "Alt" : "Shift";
        panel.Children.Add(Label(selection.Committed ? "Приложение выбрано" : "Выберите приложение", 13, Accent, FontWeights.SemiBold));
        var selectedIndex = selection.Applications.ToList().FindIndex(a => a.Key == selection.SelectedKey);
        if (selection.Applications.Count == 0)
            panel.Children.Add(Label("Включите звук в нужном приложении", 14, White, margin: new(0, 12, 0, 0)));
        else
        {
            var visible = selection.Committed ? selection.Applications.Where(a => a.Key == selection.SelectedKey)
                : selection.Applications.Skip(Math.Clamp(selectedIndex - 2, 0, Math.Max(0, selection.Applications.Count - 5))).Take(5);
            foreach (var app in visible)
            {
                var active = app.Key == selection.SelectedKey;
                var row = new Grid(); row.ColumnDefinitions.Add(new() { Width = new(32) }); row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); row.ColumnDefinitions.Add(new() { Width = new(52) });
                var image = icons.Get(app.ExecutablePath);
                if (image is not null) row.Children.Add(new Image { Source = image, Width = 22, Height = 22, HorizontalAlignment = HorizontalAlignment.Left });
                else row.Children.Add(Label("♪", 19, active ? Accent : Secondary));
                var name = Label(app.Name, 14, White, active ? FontWeights.SemiBold : FontWeights.Normal); Grid.SetColumn(name, 1); row.Children.Add(name);
                var level = Label(app.Muted ? "Mute" : $"{Math.Round(app.Volume * 100)}%", 12, active ? Accent : Secondary); level.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(level, 2); row.Children.Add(level);
                panel.Children.Add(new Border { Child = row, Padding = new(10, 10, 10, 10), CornerRadius = new(10), Margin = new(0, 7, 0, 0),
                    Background = active ? new SolidColorBrush(Color.FromArgb(25, 91, 227, 188)) : Brushes.Transparent,
                    BorderThickness = new(1), BorderBrush = active ? new SolidColorBrush(Color.FromArgb(70, 91, 227, 188)) : Brushes.Transparent });
            }
        }
        panel.Children.Add(Label(selection.Committed ? "Крутилка теперь меняет его громкость" : modifier + " + крутилка · отпустите " + modifier + ", чтобы выбрать", 11, Secondary, margin: new(0, 12, 0, 0)));
        card.Child = panel;
        if (Animate) panel.BeginAnimation(OpacityProperty, new DoubleAnimation(.45, 1, TimeSpan.FromMilliseconds(120)));
        Present(selection.Committed ? 1.9 : null);
    }

    private void Present(double? seconds)
    {
        var enter = !IsVisible || closing;
        generation++; closing = false; timer.Stop();
        card.BeginAnimation(OpacityProperty, null); card.Opacity = 1;
        offset.BeginAnimation(TranslateTransform.YProperty, null); offset.Y = 0;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null); scale.ScaleX = scale.ScaleY = 1;
        Show(); UpdateLayout(); Position(); Dispatcher.BeginInvoke(Position, DispatcherPriority.Render);
        if (enter && Animate)
        {
            var duration = TimeSpan.FromMilliseconds(180);
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
            offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(.97, 1, duration));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.97, 1, duration));
        }
        if (seconds is { } delay) { timer.Interval = TimeSpan.FromSeconds(delay); timer.Start(); }
    }

    private void FadeOut()
    {
        timer.Stop();
        if (closed) return;
        if (selecting) return;
        if (deferredMedia is { } media) { deferredMedia = null; DisplayMedia(media); return; }
        if (!Animate) { Hide(); return; }
        closing = true; var token = generation;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130));
        fade.Completed += (_, _) => { if (!closed && closing && token == generation) { Hide(); closing = false; } };
        card.BeginAnimation(OpacityProperty, fade);
        offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, TimeSpan.FromMilliseconds(130)));
    }

    private void Position()
    {
        if (closed || !IsVisible) return;
        var handle = new WindowInteropHelper(this).Handle;
        var monitor = MonitorFromWindow(GetForegroundWindow(), 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info) || !GetWindowRect(handle, out var rectangle)) return;
        var dpi = GetDpiForWindow(handle) / 96.0;
        var x = info.Work.Left + (info.Work.Right - info.Work.Left - rectangle.Right + rectangle.Left) / 2;
        var y = info.Work.Bottom - (rectangle.Bottom - rectangle.Top) - (int)(16 * dpi);
        SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
    }

    private void DetachRing()
    {
        if (ring.Parent is Panel panel) panel.Children.Remove(ring);
    }

    private static TextBlock Label(string text, double size, Brush color, FontWeight? weight = null, Thickness? margin = null)
        => new() { Text = text, FontSize = size, Foreground = color, FontWeight = weight ?? FontWeights.Normal,
            Margin = margin ?? new(), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    private static ImageSource? DecodeArtwork(byte[]? bytes)
    {
        if (bytes is null) return null;
        try
        {
            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 160; image.StreamSource = stream; image.EndInit(); image.Freeze(); return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rectangle { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rectangle Monitor; public Rectangle Work; public int Flags; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rectangle rectangle);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
