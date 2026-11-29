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
    private Brush White = new SolidColorBrush(Color.FromRgb(247, 242, 251));
    private Brush Secondary = new SolidColorBrush(Color.FromRgb(218, 208, 227));
    private Brush Accent = new SolidColorBrush(Color.FromRgb(191, 164, 222));
    private OverlayPalette palette = OverlayPalette.From(new() { Theme = OverlayTheme.Dark });
    private readonly Border card;
    private readonly Grid body = new() { Margin = new(13, 12, 13, 12) };
    private readonly OverlayMotionSurface motion = new() { IsHitTestVisible = false };
    private readonly TextBlock previewGrip;
    private readonly DispatcherTimer timer;
    private readonly TranslateTransform offset = new();
    private readonly ScaleTransform scale = new(1, 1);
    private readonly VolumeRing ring = new() { Width = 56, Height = 56 };
    private readonly ApplicationIcons icons = new();
    private int generation;
    private bool closing;
    private bool closed;
    private bool selecting;
    private MediaFeedback? deferredMedia;
    private OverlaySettings settings = new();
    private Feedback? lastVolume;
    private MediaFeedback? lastMedia;
    private ApplicationSelection? lastSelection;
    private TrackProgress? timelineProgress;
    private TextBlock? timelineText;
    private MediaTrack? shownTrack;
    private readonly DispatcherTimer playbackTimer;
    private bool preview;
    private bool pinnedPreview;
    private bool captureMode;
    private bool dragging;
    private MonitorPoint dragStart;
    private Rectangle dragRectangle;
    private MonitorInfo dragMonitor;
    private int contentGeneration;
    private string previewKind = "volume";
    private string? previewTrackIdentity;
    private string? previousSelectionKey;
    private byte[]? cachedArtworkBytes;
    private ImageSource? cachedArtwork;
    public Func<string, ImageSource?>? ApplicationIconProvider { get; set; }
    public Func<IReadOnlyList<ApplicationChoice>>? PreviewApplicationsProvider { get; set; }
    public bool PreviewPinned => pinnedPreview;
    public event Action<int, int>? PlacementChanged;
    public event Action<ImageSource>? PreviewRendered;
    public Func<MediaTrack?>? MediaProvider { get; set; }
    public bool AnimationsEnabled { get; set; } = true;
    private bool Animate => AnimationsEnabled && SystemParameters.ClientAreaAnimation;

    public OverlayWindow()
    {
        Width = 324; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
        AllowsTransparency = true; Background = Brushes.Transparent;
        var transforms = new TransformGroup(); transforms.Children.Add(scale); transforms.Children.Add(offset);
        card = new Border { Margin = new(12), CornerRadius = new(16),
            Background = new SolidColorBrush(Color.FromArgb(247, 64, 61, 71)), BorderBrush = new SolidColorBrush(Color.FromArgb(40, 227, 216, 239)),
            BorderThickness = new(1), RenderTransform = transforms, RenderTransformOrigin = new(.5, .5),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Opacity = .3, Color = Colors.Black } };
        var composition = new Grid();
        composition.RowDefinitions.Add(new() { Height = GridLength.Auto }); composition.RowDefinitions.Add(new() { Height = GridLength.Auto });
        Grid.SetRowSpan(motion, 2); composition.Children.Add(motion);
        previewGrip = Label("Предпросмотр · перетащите", 10, Accent, margin: new(13, 10, 13, 0));
        previewGrip.Visibility = Visibility.Collapsed; composition.Children.Add(previewGrip);
        Grid.SetRow(body, 1); composition.Children.Add(body);
        composition.SizeChanged += (_, _) => composition.Clip = new RectangleGeometry(new Rect(composition.RenderSize), card.CornerRadius.TopLeft - 1, card.CornerRadius.TopLeft - 1);
        card.Child = composition; Content = card;
        timer = new() { Interval = TimeSpan.FromSeconds(1.65) };
        timer.Tick += (_, _) => FadeOut();
        playbackTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
        playbackTimer.Tick += (_, _) => { RefreshTimeline(); PublishPreview(); }; playbackTimer.Start();
        MouseEnter += (_, _) => timer.Stop(); MouseLeave += (_, _) => { if (IsVisible && !selecting && !pinnedPreview) timer.Start(); };
        PreviewMouseLeftButtonDown += BeginDrag; PreviewMouseMove += MoveDrag; PreviewMouseLeftButtonUp += EndDrag;
        LostMouseCapture += (_, _) => FinishDrag();
        Closed += (_, _) => { closed = true; generation++; timer.Stop(); playbackTimer.Stop(); };
        ApplySettings(new());
    }

    public void ApplySettings(OverlaySettings value)
    {
        settings = value.Normalize();
        palette = OverlayPalette.From(settings); White = new SolidColorBrush(palette.Text); Secondary = new SolidColorBrush(palette.Secondary); Accent = new SolidColorBrush(palette.Accent);
        Width = settings.Width * settings.ScalePercent / 100d + 24;
        card.LayoutTransform = new ScaleTransform(settings.ScalePercent / 100d, settings.ScalePercent / 100d);
        card.Background = palette.Surface(settings.OpacityPercent);
        card.BorderBrush = new LinearGradientBrush(Color.FromArgb(170, palette.Rim.R, palette.Rim.G, palette.Rim.B), Color.FromArgb(80, palette.Rim.R, palette.Rim.G, palette.Rim.B), 90);
        card.CornerRadius = new(settings.Shape == OverlayShape.Rounded ? 19 : 10);
        previewGrip.Foreground = Accent; motion.AccentColor = palette.Accent;
        motion.InvalidateVisual(); ring.InvalidateVisual();
        if (!IsVisible) return;
        if (lastVolume is { } volume) Display(volume);
        else if (lastMedia is { } media) DisplayMedia(media);
        else if (lastSelection is { } selection) DisplaySelection(selection);
    }

    public void Preview(string kind, MediaTrack? track)
    {
        previewKind = kind; previewTrackIdentity = track?.Identity ?? MediaProvider?.Invoke()?.Identity; preview = true; selecting = false;
        if (kind == "track") DisplayMedia(new(null, new("Предыдущий трек", "Исполнитель", "Альбом", true),
            track is { HasTitle: true } ? track : new("Пример трека", "Исполнитель", "Альбом", true, Position: TimeSpan.FromSeconds(72), Duration: TimeSpan.FromSeconds(214)), "Сейчас играет", TrackChanged: true));
        else if (kind == "selection")
        {
            var choices = PreviewApplicationsProvider?.Invoke();
            choices = choices is { Count: > 0 } ? choices.Take(3).ToArray() : [new("music", "Яндекс Музыка", .38, false, true), new("browser", "Браузер", .65, false, true), new("chat", "Discord", .5, false, true)];
            DisplaySelection(new(choices, choices[0].Key, false));
        }
        else Display(new("music", "Яндекс Музыка", new(true, "Громкость", .38, false, ["Яндекс Музыка"])));
    }

    internal void ExportMediaGuides(string directory)
    {
        var sample = new MediaTrack("Пример трека", "", "", true,
            Position: TimeSpan.FromSeconds(72), Duration: TimeSpan.FromSeconds(214));
        ExportGuide(Path.Combine(directory, "seek.png"), () => DisplayMedia(new(MediaCommand.NavigateForward, sample,
            sample with { Position = sample.Position + TimeSpan.FromSeconds(MediaNavigation.SecondsPerDetent) }, "Перемотка вперёд")));
        ExportGuide(Path.Combine(directory, "switch.png"), () => DisplayMedia(new(MediaCommand.SwitchNext, sample,
            sample with { Title = "Новый трек", Position = TimeSpan.Zero }, "Следующий трек", TrackChanged: true)));
        ExportGuide(Path.Combine(directory, "pause.png"), () => DisplayMedia(new(MediaCommand.ToggleSelectedPlayback, sample,
            sample with { Playing = false }, "Пауза")));
        ExportGuide(Path.Combine(directory, "photos.png"), () => DisplayMedia(new(MediaCommand.SwitchNext, null, null,
            "Листание вперёд", ApplicationName: "Фотографии Windows")));
    }

    public void EndPreview() => preview = false;

    public void SetPreviewPinned(bool value)
    {
        if (pinnedPreview == value || closed) return;
        pinnedPreview = value; previewGrip.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        Cursor = value ? Cursors.SizeAll : Cursors.Arrow;
        if (value) Preview(previewKind, MediaProvider?.Invoke());
        else if (preview) { preview = false; timer.Stop(); Hide(); }
        else if (IsVisible && !selecting) { timer.Interval = TimeSpan.FromSeconds(settings.VolumeSeconds); timer.Start(); }
    }

    public void Display(Feedback feedback)
    {
        if (closed || selecting) return;
        var previous = lastVolume;
        var direction = feedback.Result.Volume < previous?.Result.Volume ? -1 : 1;
        lastVolume = feedback; lastMedia = null; lastSelection = null; timelineProgress = null; timelineText = null;
        var track = settings.ShowTrackOnVolume && (preview || feedback.Label.Contains("Яндекс", StringComparison.OrdinalIgnoreCase)
            || feedback.Result.ApplicationNames?.Any(a => a.Contains("Яндекс", StringComparison.OrdinalIgnoreCase) || a.Contains("Yandex", StringComparison.OrdinalIgnoreCase)) == true)
            ? MediaProvider?.Invoke() : null;
        var effective = feedback.Result.Muted ? 0 : feedback.Result.Volume ?? 0;
        var panel = new StackPanel();
        var top = new Grid(); top.ColumnDefinitions.Add(new() { Width = new(56) }); top.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); top.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var artwork = (settings.ShowArtwork ? GetArtwork(track?.Artwork) : null) ?? ApplicationIconProvider?.Invoke(feedback.Result.ApplicationNames?.FirstOrDefault() ?? feedback.Label);
        var art = new Grid { Width = 56, Height = 56 };
        DetachRing(); ring.ShowLabel = false; ring.AccentColor = palette.Accent; ring.LabelBrush = White;
        ring.SetLevel(effective, feedback.Result.Muted, Animate); ring.Respond(direction, Animate); art.Children.Add(ring);
        if (!feedback.Result.Muted)
        {
            var cover = new Border { Width = 44, Height = 44, CornerRadius = new(8), Background = new SolidColorBrush(Color.FromArgb(65, palette.Accent.R, palette.Accent.G, palette.Accent.B)) };
            cover.Child = artwork is not null ? new Image { Source = artwork, Stretch = Stretch.UniformToFill, Clip = new RectangleGeometry(new Rect(0, 0, 44, 44), 8, 8) }
                : new NavigationIcon { Kind = "speaker", Width = 21, Height = 21, Foreground = White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            art.Children.Add(cover);
        }
        top.Children.Add(art);
        var info = new StackPanel { Margin = new(11, 2, 7, 0), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(info, 1); top.Children.Add(info);
        info.Children.Add(Label(feedback.Label, 13, White, FontWeights.SemiBold));
        var action = !feedback.Result.Changed ? "Регулировка недоступна" : feedback.Kind switch
        {
            AudioFeedbackKind.Muted => "Звук выключен", AudioFeedbackKind.Restored => "Звук возвращён", AudioFeedbackKind.Ducked => "Приглушение", _ => "Громкость"
        };
        info.Children.Add(Label(track?.HasTitle == true ? track.Title : action, 12, Secondary, margin: new(0, 4, 0, 0)));
        if (!string.IsNullOrWhiteSpace(track?.Artist)) info.Children.Add(Label(track.Artist, 10, Secondary, margin: new(0, 3, 0, 0)));
        var percentage = Label(feedback.Result.Muted ? "Mute" : feedback.Result.Volume is null ? "—" : $"{Math.Round(effective * 100)}%", 16,
            feedback.Result.Muted ? new SolidColorBrush(Color.FromRgb(220, 171, 192)) : White, FontWeights.SemiBold);
        percentage.Margin = new(3, 0, 0, 0); Grid.SetColumn(percentage, 2); top.Children.Add(percentage); panel.Children.Add(top);
        var levelRow = new Grid { Margin = new(0, 10, 0, 0) }; levelRow.ColumnDefinitions.Add(new() { Width = new(29) }); levelRow.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        levelRow.Children.Add(new NavigationIcon { Kind = feedback.Result.Muted ? "muted" : "speaker", Width = 17, Height = 17, Foreground = Secondary });
        var level = new TrackProgress { Height = 7, VerticalAlignment = VerticalAlignment.Center, AccentColor = feedback.Result.Muted ? Color.FromRgb(212, 163, 184) : palette.Accent, Progress = effective };
        if (Animate && !captureMode) level.BeginAnimation(TrackProgress.ProgressProperty, new DoubleAnimation(previous?.Result.Muted == true ? 0 : previous?.Result.Volume ?? 0, effective, TimeSpan.FromMilliseconds(180)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        Grid.SetColumn(level, 1); levelRow.Children.Add(level); panel.Children.Add(levelRow);
        if (!feedback.Result.Changed)
        {
            var reason = Label(feedback.Result.Message, 11, Secondary, margin: new(0, 10, 0, 0)); reason.TextWrapping = TextWrapping.Wrap; panel.Children.Add(reason);
        }
        SetBody(panel, feedback.Kind is AudioFeedbackKind.Muted or AudioFeedbackKind.Restored); Present(feedback.Result.Changed ? settings.VolumeSeconds : Math.Max(3, settings.VolumeSeconds));
        Respond(direction, feedback.Result.Muted);
    }
    public void DisplayMedia(MediaFeedback feedback)
    {
        if (closed) return;
        if (selecting) { deferredMedia = feedback; return; }
        lastMedia = feedback; lastVolume = null; lastSelection = null;
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new(settings.ShowArtwork ? 52 : 0) }); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        var artwork = GetArtwork(feedback.Current?.Artwork);
        var cover = new Border { Width = 52, Height = 52, CornerRadius = new(9), Background = new SolidColorBrush(Color.FromRgb(85, 76, 97)), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top };
        var symbol = feedback.IsTargeted ? feedback.Command == MediaCommand.ToggleSelectedPlayback
            ? feedback.Message == "Пауза" ? "Ⅱ" : "▶" : feedback.Direction > 0 ? "→" : "←" : "♪";
        cover.Child = artwork is null ? new TextBlock { Text = symbol, FontSize = 26, Foreground = Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            : new Image { Source = artwork, Stretch = Stretch.UniformToFill, Clip = new RectangleGeometry(new Rect(0, 0, 52, 52), 9, 9) };
        if (settings.ShowArtwork) grid.Children.Add(cover);
        var details = new StackPanel { Margin = new(settings.ShowArtwork ? 11 : 0, 0, 0, 0) }; Grid.SetColumn(details, 1); grid.Children.Add(details);
        details.Children.Add(Label(feedback.Message, 10, Accent, FontWeights.SemiBold));
        var song = feedback.Current;
        shownTrack = song;
        var title = TrackTitle(song?.HasTitle == true ? song.Title : feedback.IsTargeted ? feedback.ApplicationName ?? "Управление медиа"
            : feedback.Success ? "Получаем название трека…" : "Яндекс Музыка");
        title.ToolTip = song?.Title; details.Children.Add(title);
        if (!string.IsNullOrWhiteSpace(song?.Artist)) details.Children.Add(Label(song.Artist, 11, Secondary, margin: new(0, 3, 0, 0)));
        if (settings.ShowAlbum && !string.IsNullOrWhiteSpace(song?.Album)) details.Children.Add(Label(song.Album, 10, Secondary, margin: new(0, 3, 0, 0)));
        var panel = new StackPanel(); panel.Children.Add(grid);
        timelineProgress = null; timelineText = null;
        if (settings.ShowTimeline && song?.Duration > TimeSpan.Zero)
        {
            timelineProgress = new() { Height = 6, Margin = new(0, 9, 0, 5), AccentColor = palette.Accent };
            timelineText = Label("", 10, Secondary); panel.Children.Add(timelineProgress); panel.Children.Add(timelineText); RefreshTimeline();
            if (feedback.IsNavigation && Animate && feedback.Previous is { } before)
                timelineProgress.BeginAnimation(TrackProgress.ProgressProperty,
                    new DoubleAnimation(Math.Clamp(before.Position.TotalSeconds / song.Duration.TotalSeconds, 0, 1),
                        timelineProgress.Progress, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.Stop });
        }
        if (settings.ShowPreviousTrack && feedback.TrackChanged && feedback.Previous is { HasTitle: true } previous)
        {
            var from = Label("Было: " + previous.Title + " · " + previous.Artist, 10, Secondary, margin: new(0, 8, 0, 0));
            from.ToolTip = previous.Title + " — " + previous.Artist; panel.Children.Add(from);
        }
        else if (!feedback.Success && !feedback.IsTargeted) details.Children.Add(Label("Другие приложения не затронуты", 11, Secondary, margin: new(0, 9, 0, 0)));
        SetBody(panel, feedback.TrackChanged, feedback.Direction);
        if (Animate)
        {
            var slide = new TranslateTransform(); details.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(feedback.Direction * 10, 0, TimeSpan.FromMilliseconds(210)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            details.BeginAnimation(OpacityProperty, new DoubleAnimation(.15, 1, TimeSpan.FromMilliseconds(180)));
        }
        Present(settings.TrackSeconds);
        Respond(feedback.Direction);
    }

    public void DisplaySelection(ApplicationSelection selection)
    {
        if (closed) return;
        selecting = !selection.Committed && !preview;
        lastSelection = selection; lastVolume = null; lastMedia = null; timelineProgress = null; timelineText = null;
        var panel = new StackPanel();
        var modifier = selection.Modifier == ShortcutModifiers.Control ? "Ctrl" : selection.Modifier == ShortcutModifiers.Alt ? "Alt" : "Shift";
        if (settings.ShowHints) panel.Children.Add(Label(selection.Committed ? "Приложение выбрано" : "Выберите приложение", 12, Accent, FontWeights.SemiBold));
        var selectedIndex = selection.Applications.ToList().FindIndex(a => a.Key == selection.SelectedKey);
        if (selection.Applications.Count == 0)
            panel.Children.Add(Label("Включите звук в нужном приложении", 14, White, margin: new(0, 12, 0, 0)));
        else
        {
            var visible = (selection.Committed ? selection.Applications.Where(a => a.Key == selection.SelectedKey)
                : selection.Applications.Skip(Math.Clamp(selectedIndex - 2, 0, Math.Max(0, selection.Applications.Count - 5))).Take(5)).ToArray();
            const int rowHeight = 34;
            var list = new Grid { Height = visible.Length * rowHeight, ClipToBounds = true };
            var targetRow = Math.Max(0, Array.FindIndex(visible, a => a.Key == selection.SelectedKey));
            var oldRow = Array.FindIndex(visible, a => a.Key == previousSelectionKey);
            var travel = new TranslateTransform(0, targetRow * rowHeight);
            var highlight = new Border { Height = rowHeight - 2, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new(7),
                Background = new LinearGradientBrush(Color.FromArgb(105, palette.Accent.R, palette.Accent.G, palette.Accent.B), Color.FromArgb(45, palette.Accent.R, palette.Accent.G, palette.Accent.B), 0),
                BorderBrush = new SolidColorBrush(Color.FromArgb(100, palette.Accent.R, palette.Accent.G, palette.Accent.B)), BorderThickness = new(1), RenderTransform = travel };
            list.Children.Add(highlight);
            highlight.Child = new Border
            {
                Width = 3, CornerRadius = new(2), Background = Accent,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new(3, 4, 0, 4)
            };
            if (Animate && oldRow >= 0 && !selection.Committed && !captureMode)
                travel.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(oldRow * rowHeight, targetRow * rowHeight, TimeSpan.FromMilliseconds(190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            var rows = new StackPanel(); list.Children.Add(rows); panel.Children.Add(list);
            foreach (var app in visible)
            {
                var active = app.Key == selection.SelectedKey;
                var row = new Grid(); row.ColumnDefinitions.Add(new() { Width = new(32) }); row.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); row.ColumnDefinitions.Add(new() { Width = new(52) });
                var image = icons.Get(app.ExecutablePath);
                if (image is not null) row.Children.Add(new Image { Source = image, Width = 22, Height = 22, HorizontalAlignment = HorizontalAlignment.Left });
                else row.Children.Add(Label("♪", 19, active ? Accent : Secondary));
                var name = Label(app.Name, 12, White, active ? FontWeights.SemiBold : FontWeights.Normal); Grid.SetColumn(name, 1); row.Children.Add(name);
                FrameworkElement indicator = active
                    ? new System.Windows.Shapes.Path { Data = Geometry.Parse("M1,6 L5,10 12,2"),
                        Stroke = White, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center }
                    : Label(app.Muted ? "Mute" : $"{Math.Round(app.Volume * 100)}%", 12, Secondary);
                indicator.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(indicator, 2); row.Children.Add(indicator);
                rows.Children.Add(new Border { Child = row, Height = rowHeight - 2, Padding = new(8, 4, 8, 4), Margin = new(0, 0, 0, 2), Background = Brushes.Transparent });
            }
        }
        var hint = Label(selection.Committed ? "Крутилка теперь меняет его громкость" : modifier + " + крутилка · отпустите " + modifier + ", чтобы выбрать", 10, Secondary, margin: new(0, 9, 0, 0));
        hint.TextWrapping = TextWrapping.Wrap; if (settings.ShowHints) panel.Children.Add(hint);
        var oldIndex = selection.Applications.ToList().FindIndex(a => a.Key == previousSelectionKey);
        var turn = oldIndex >= 0 && selectedIndex < oldIndex ? -1 : 1;
        previousSelectionKey = selection.SelectedKey;
        SetBody(panel);
        if (Animate) panel.BeginAnimation(OpacityProperty, new DoubleAnimation(.45, 1, TimeSpan.FromMilliseconds(120)));
        Present(selection.Committed || preview ? settings.VolumeSeconds : null);
        Respond(turn);
    }

    private void Present(double? seconds)
    {
        if (captureMode) return;
        var enter = !IsVisible || closing;
        generation++; closing = false; timer.Stop();
        card.BeginAnimation(OpacityProperty, null); card.Opacity = 1;
        offset.BeginAnimation(TranslateTransform.YProperty, null); offset.Y = 0;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null); scale.BeginAnimation(ScaleTransform.ScaleYProperty, null); scale.ScaleX = scale.ScaleY = 1;
        Show(); UpdateLayout(); Position(); Dispatcher.BeginInvoke(Position, DispatcherPriority.Render);
        PublishPreview();
        if (enter && Animate)
        {
            var duration = TimeSpan.FromMilliseconds(180);
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
            offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(.97, 1, duration));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.97, 1, duration));
        }
        if (!pinnedPreview && seconds is { } delay) { timer.Interval = TimeSpan.FromSeconds(preview ? Math.Max(8, delay) : delay); timer.Start(); }
    }

    private void FadeOut()
    {
        timer.Stop();
        if (closed || !IsVisible) return;
        if (selecting || pinnedPreview) return;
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
        if (closed || !IsVisible || dragging) return;
        var handle = new WindowInteropHelper(this).Handle;
        var screens = System.Windows.Forms.Screen.AllScreens;
        var monitor = settings.Monitor >= 0 && settings.Monitor < screens.Length
            ? MonitorFromPoint(new() { X = screens[settings.Monitor].Bounds.Left + 1, Y = screens[settings.Monitor].Bounds.Top + 1 }, 2)
            : MonitorFromWindow(settings.Monitor == -2 ? IntPtr.Zero : GetForegroundWindow(), settings.Monitor == -2 ? 1u : 2u);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info) || !GetWindowRect(handle, out var rectangle)) return;
        var dpi = GetDpiForWindow(handle) / 96.0;
        var position = OverlayPlacement.Calculate(info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top,
            rectangle.Right - rectangle.Left, rectangle.Bottom - rectangle.Top, settings, dpi);
        SetWindowPos(handle, IntPtr.Zero, (int)Math.Round(position.X), (int)Math.Round(position.Y), 0, 0, 0x0001 | 0x0004 | 0x0010);
    }

    private void SetBody(FrameworkElement content, bool transition = false, int direction = 1)
    {
        var old = body.Children.OfType<FrameworkElement>().LastOrDefault();
        body.Children.Clear(); var token = ++contentGeneration;
        if (!transition || !Animate || old is null || captureMode) { body.Children.Add(content); return; }
        body.Children.Add(old); body.Children.Add(content); old.IsHitTestVisible = false;
        var slide = new TranslateTransform(); content.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(14 * direction, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        content.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130));
        fade.Completed += (_, _) => { if (contentGeneration == token) body.Children.Remove(old); };
        old.BeginAnimation(OpacityProperty, fade);
    }

    private void Respond(int direction, bool muted = false)
    {
        motion.Respond(direction, settings.MotionIntensityPercent / 100d, muted, Animate && !captureMode);
        if (!Animate || captureMode) return;
        DoubleAnimationUsingKeyFrames Response(double initial)
        {
            var result = new DoubleAnimationUsingKeyFrames();
            result.KeyFrames.Add(new LinearDoubleKeyFrame(initial, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            result.KeyFrames.Add(new EasingDoubleKeyFrame(1 + settings.MotionIntensityPercent * .00008,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            result.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(350)), new CubicEase { EasingMode = EasingMode.EaseOut }));
            return result;
        }
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Response(scale.ScaleX));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Response(scale.ScaleY));
    }

    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        if (!pinnedPreview || e.ChangedButton != MouseButton.Left) return;
        for (var source = e.OriginalSource as DependencyObject; source is not null; source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source))
            if (source is Button) return;
        var handle = new WindowInteropHelper(this).Handle;
        if (!GetCursorPos(out var cursor) || !StartPreviewDrag(new(cursor.X, cursor.Y))) return;
        CaptureMouse(); e.Handled = true;
    }

    private void MoveDrag(object sender, MouseEventArgs e)
    {
        if (!dragging || !GetCursorPos(out var cursor)) return;
        DragPreviewTo(new(cursor.X, cursor.Y)); e.Handled = true;
    }

    internal bool StartPreviewDrag(Point cursor)
    {
        if (!pinnedPreview) return false;
        var handle = new WindowInteropHelper(this).Handle;
        dragMonitor = new() { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetWindowRect(handle, out dragRectangle) || !GetMonitorInfo(MonitorFromWindow(handle, 2), ref dragMonitor)) return false;
        dragStart = new() { X = (int)cursor.X, Y = (int)cursor.Y }; dragging = true; timer.Stop(); return true;
    }

    internal void DragPreviewTo(Point cursor)
    {
        if (!dragging) return;
        var x = Math.Clamp(dragRectangle.Left + (int)cursor.X - dragStart.X, dragMonitor.Work.Left,
            Math.Max(dragMonitor.Work.Left, dragMonitor.Work.Right - dragRectangle.Right + dragRectangle.Left));
        var y = Math.Clamp(dragRectangle.Top + (int)cursor.Y - dragStart.Y, dragMonitor.Work.Top,
            Math.Max(dragMonitor.Work.Top, dragMonitor.Work.Bottom - dragRectangle.Bottom + dragRectangle.Top));
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
    }

    private void EndDrag(object sender, MouseButtonEventArgs e)
    {
        if (!dragging) return;
        FinishDrag(); ReleaseMouseCapture(); e.Handled = true;
    }

    internal void FinishDrag()
    {
        if (!dragging) return;
        dragging = false;
        var handle = new WindowInteropHelper(this).Handle;
        if (!GetWindowRect(handle, out var rectangle)) return;
        var offsets = OverlayPlacement.OffsetsForPosition(rectangle.Left, rectangle.Top, dragMonitor.Work.Left, dragMonitor.Work.Top,
            dragMonitor.Work.Right - dragMonitor.Work.Left, dragMonitor.Work.Bottom - dragMonitor.Work.Top,
            rectangle.Right - rectangle.Left, rectangle.Bottom - rectangle.Top, settings, GetDpiForWindow(handle) / 96d);
        PlacementChanged?.Invoke(offsets.X, offsets.Y);
    }

    public void ExportGuide(string kind, string path) => ExportGuide(path, () => Preview(kind, MediaProvider?.Invoke()));

    private void ExportGuide(string path, Action render)
    {
        captureMode = true; AnimationsEnabled = false; pinnedPreview = false;
        render();
        card.Margin = new(0); card.Width = settings.Width; card.RenderTransform = Transform.Identity; card.LayoutTransform = Transform.Identity; card.Effect = null;
        card.Measure(new Size(settings.Width, double.PositiveInfinity)); card.Arrange(new Rect(new Point(), card.DesiredSize)); card.UpdateLayout();
        if (card.Child is Grid composition) composition.Clip = new RectangleGeometry(new Rect(composition.RenderSize), 15, 15);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth * 2), (int)Math.Ceiling(card.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(card); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); using var stream = File.Create(path); encoder.Save(stream);
        captureMode = false;
    }

    private void RefreshTimeline()
    {
        var live = MediaProvider?.Invoke();
        if (pinnedPreview && preview && previewKind != "selection" && live is { HasTitle: true } && previewTrackIdentity != live.Identity)
        { Preview(previewKind, live); return; }
        if (timelineText is null || timelineProgress is null || shownTrack is null) return;
        var track = lastMedia?.IsNavigation != true && live?.Identity == shownTrack.Identity ? live : shownTrack;
        if (track.Duration <= TimeSpan.Zero) return;
        timelineProgress.Progress = Math.Clamp(track.Position.TotalSeconds / track.Duration.TotalSeconds, 0, 1);
        timelineText.Text = FormatTime(track.Position) + " / " + FormatTime(track.Duration) + (track.Playing ? "" : " · Пауза");
    }

    private void PublishPreview()
    {
        if (!pinnedPreview || !IsVisible || ActualWidth < 1 || ActualHeight < 1) return;
        var image = new RenderTargetBitmap((int)Math.Ceiling(ActualWidth), (int)Math.Ceiling(ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(this); image.Freeze(); PreviewRendered?.Invoke(image);
    }

    internal Rect ScreenBounds
    {
        get
        {
            var handle = new WindowInteropHelper(this).Handle;
            return handle != IntPtr.Zero && GetWindowRect(handle, out var bounds)
                ? new(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top) : Rect.Empty;
        }
    }
    internal double DpiScale => GetDpiForWindow(new WindowInteropHelper(this).Handle) / 96d;

    private static string FormatTime(TimeSpan value) => value.TotalHours >= 1 ? value.ToString(@"h\:mm\:ss") : value.ToString(@"m\:ss");
    private TextBlock TrackTitle(string title)
    {
        var text = Label(title, 14, White, FontWeights.SemiBold, new(0, 4, 0, 0));
        text.TextWrapping = TextWrapping.Wrap; text.MaxHeight = 38; text.ToolTip = title; return text;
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

    private ImageSource? GetArtwork(byte[]? bytes)
    {
        if (ReferenceEquals(bytes, cachedArtworkBytes)) return cachedArtwork;
        cachedArtworkBytes = bytes; cachedArtwork = DecodeArtwork(bytes); return cachedArtwork;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rectangle { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rectangle Monitor; public Rectangle Work; public int Flags; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(MonitorPoint point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rectangle rectangle);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out MonitorPoint point);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
