using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation;
using KnobMixer.Controls;
using KnobMixer.ViewModels;

namespace KnobMixer.Services;

public static class UiVerification
{
    public static void Run(MainWindow window, MainViewModel model, OverlayWindow liveOverlay, string report, Action quit, double captureDpi = 96)
    {
        List<string> checks = [];
        var step = 0;
        SetupWindow? setup = null;
        OverlayWindow? overlay = null;
        Rect originalBounds = Rect.Empty;
        double motionPhase = 0;
        MediaTrack? lateTrack = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        void Shot(Window target, string name) => Capture(target, Path.ChangeExtension(report, name + ".png"), captureDpi);
        timer.Tick += (_, _) =>
        {
            try
            {
                switch (step++)
                {
                    case 0:
                        Verify(window.IsLoaded && model.Page == 0, "Welcome is the default page", checks);
                        Verify(!Find<Slider>(window).Any(s => s.IsVisible), "Welcome does not expose configuration sliders", checks);
                        Verify(Find<Image>(window).Count(i => i.IsVisible && i.Source is not null) >= 6, "Welcome includes audio and media overlay screenshots", checks);
                        Verify(Find<TextBlock>(window).Any(t => t.IsVisible && t.Text == model.PauseBindingLabel)
                            && Find<TextBlock>(window).Any(t => t.IsVisible && t.Text == model.SeekBindingLabel),
                            "Welcome displays the configured media shortcuts", checks);
                        model.Search = "__no_matching_application__";
                        Verify(model.NoVisibleApplications, "Application search filters rows", checks); model.Search = "";
                        model.StepPercent = 5; model.PolicyIndex = 0;
                        Verify(model.PolicyExample.Contains("25% и 25%"), "Quietest preview follows step", checks);
                        model.PolicyIndex = 1;
                        Verify(model.PolicyExample.Contains("25% и 65%"), "Difference preview follows step", checks);
                        model.PolicyIndex = 2;
                        Verify(model.PolicyExample.Contains("не изменится"), "Strict preview is explicit", checks);
                        model.StepPercent = 2; model.PolicyIndex = 0;
                        var shortcut = new Shortcut(0x4D, ShortcutModifiers.Control | ShortcutModifiers.Alt);
                        Verify(model.AssignShortcut(shortcut, false, null) is null, "Group shortcut is configurable", checks);
                        Verify(model.AssignShortcut(shortcut, true, null) is not null, "Duplicate shortcut is rejected", checks);
                        model.AssignShortcut(new(), false, null);
                        if (model.Applications.FirstOrDefault() is { } app)
                        {
                            app.IsSelected = true;
                            Verify(model.Settings.ActiveGroup.Includes(app.Key), "Application selection updates audio configuration", checks);
                            Verify(model.AssignShortcut(new(0x4B, ShortcutModifiers.Control | ShortcutModifiers.Alt), false, app) is null, "Application mute shortcut is configurable", checks);
                            model.AssignShortcut(new(), false, app);
                        }
                        model.ThemeIndex = 2; break;
                    case 1:
                        Shot(window, "home-dark"); model.OpenControlCommand.Execute(null); break;
                    case 2:
                        Verify(model.Page == 1 && model.ControlTab == 0, "Welcome opens wheel configuration", checks);
                        Shot(window, "wheel"); model.ControlTab = 1; break;
                    case 3: Shot(window, "applications"); model.ControlTab = 2; break;
                    case 4: Shot(window, "shortcuts"); model.Page = 3; break;
                    case 5:
                        var colorPicker = Find<ComboBox>(window).Single(box => box.IsVisible
                            && AutomationProperties.GetName(box) == "Цвет интерфейса и плашки");
                        var originalAccent = ((SolidColorBrush)Application.Current.Resources["AccentBrush"]).Color;
                        var originalPage = ((SolidColorBrush)Application.Current.Resources["PageBrush"]).Color;
                        colorPicker.SelectedIndex = (int)OverlayAccent.Teal;
                        Verify(model.Settings.Overlay.Accent == OverlayAccent.Teal
                            && ((SolidColorBrush)Application.Current.Resources["AccentBrush"]).Color != originalAccent
                            && ((SolidColorBrush)Application.Current.Resources["PageBrush"]).Color != originalPage,
                            "The color picker recolors the application and overlay together", checks);
                        model.ResetOverlayCommand.Execute(null);
                        Verify(model.ThemeColorIndex == (int)OverlayAccent.Teal, "Resetting the overlay preserves the application color", checks);
                        break;
                    case 6:
                        Shot(window, "preferences-teal-dark");
                        model.ThemeIndex = 1;
                        Verify(!ThemeService.IsDark && model.ThemeColorIndex == (int)OverlayAccent.Teal, "Light mode preserves the selected color", checks);
                        Shot(window, "preferences-teal-light");
                        model.Page = 0; Shot(window, "home-light");
                        model.ThemeIndex = 2; Verify(ThemeService.IsDark, "Dark theme applies", checks);
                        model.OpenOverlayCommand.Execute(null); break;
                    case 7:
                        Verify(liveOverlay.IsVisible && liveOverlay.PreviewPinned, "Editor pins the actual overlay on the display", checks);
                        Verify(model.ThemeColors.Count == 8 && model.ThemeColors.Select(option => option.Swatch.ToString()).Distinct().Count() == 8,
                            "Appearance offers eight distinct color swatches", checks);
                        Verify(Find<Button>(window).Any(b => b.Command == model.PreviewOverlayCommand && b.IsVisible), "Editor exposes action previews", checks);
                        model.OverlayWidth = 260; model.OverlayScale = 80; model.OverlayVolumeSeconds = .5;
                        Verify(Math.Abs(liveOverlay.Width - 208) < 1, "Editor updates actual overlay width and scale immediately", checks);
                        Shot(window, "overlay-appearance");
                        model.ThemeIndex = 1; Shot(window, "overlay-light"); model.ThemeIndex = 2;
                        model.OverlayTab = 1;
                        model.OverlayAnchorIndex = (int)OverlayAnchor.Center; model.SetOverlayOffsets(0, 0);
                        originalBounds = liveOverlay.ScreenBounds; break;
                    case 8:
                        var anchorPicker = Find<ListBox>(window).Single(list => list.IsVisible && list.Items.Count == 9);
                        anchorPicker.SelectedIndex = (int)OverlayAnchor.CenterRight;
                        Verify(model.Settings.Overlay.Anchor == OverlayAnchor.CenterRight, "Visual position picker changes the live overlay anchor", checks);
                        anchorPicker.SelectedIndex = (int)OverlayAnchor.Center;
                        model.SetOverlayOffsets(20, 30);
                        var moved = liveOverlay.ScreenBounds;
                        Verify(Math.Abs(moved.X - originalBounds.X - 20 * liveOverlay.DpiScale) <= 2 && Math.Abs(moved.Y - originalBounds.Y - 30 * liveOverlay.DpiScale) <= 2,
                            "Position fields move the real overlay in screen coordinates", checks);
                        var previousX = model.OverlayOffsetX; var previousY = model.OverlayOffsetY;
                        Verify(liveOverlay.StartPreviewDrag(new(100, 100)), "Pinned overlay accepts a placement drag", checks);
                        liveOverlay.DragPreviewTo(new(140, 75)); liveOverlay.FinishDrag();
                        Verify(Math.Abs(model.OverlayOffsetX - previousX - 40 / liveOverlay.DpiScale) <= 1
                            && Math.Abs(model.OverlayOffsetY - previousY + 25 / liveOverlay.DpiScale) <= 1,
                            "Dragging the real overlay commits its offsets to settings", checks);
                        Shot(window, "overlay-placement"); model.OverlayTab = 2; break;
                    case 9:
                        model.OverlayAutomaticTracks = false;
                        Verify(!model.Settings.Overlay.ShowAutomaticTrackChanges, "Automatic track notifications can be disabled", checks);
                        Shot(window, "overlay-events"); break;
                    case 10:
                        Verify(liveOverlay.IsVisible && liveOverlay.PreviewPinned, "Pinned preview survives the normal notification timeout", checks);
                        model.LiveOverlayPreview = false;
                        Verify(!liveOverlay.IsVisible && !liveOverlay.PreviewPinned, "Disabling preview removes its real window", checks);
                        model.LiveOverlayPreview = true; break;
                    case 11:
                        Verify(liveOverlay.IsVisible, "Preview can be enabled again", checks);
                        window.Hide(); Verify(!liveOverlay.IsVisible && !liveOverlay.PreviewPinned, "Hiding the editor releases pinned preview", checks);
                        window.Show(); model.Page = 0;
                        Verify(!liveOverlay.PreviewPinned, "Leaving the editor releases pinned preview", checks);
                        model.ResetOverlayCommand.Execute(null);
                        window.Width = 940; window.Height = 680; break;
                    case 12:
                        Shot(window, "home-small"); window.Width = 1080; window.Height = 800;
                        foreach (var item in model.Applications.ToArray()) item.IsSelected = false;
                        model.AddApplication(Environment.ProcessPath!);
                        setup = new SetupWindow(model) { Owner = window }; setup.Show(); break;
                    case 13:
                        Verify(setup?.IsLoaded == true, "Setup wizard loads", checks); Shot(setup!, "setup"); Click(setup!, "Пропустить проверку"); break;
                    case 14:
                        Verify(Find<TextBlock>(setup!).Any(t => t.Text == "Выберите приложения"), "Setup offers application selection", checks);
                        Click(setup!, "Продолжить"); break;
                    case 15:
                        Verify(Find<TextBlock>(setup!).Any(t => t.Text == "Проверьте управление"), "Setup offers live control check", checks);
                        Click(setup!, "Начать пользоваться"); setup = null;
                        Verify(model.Settings.SetupCompleted, "Setup saves its completed state", checks);
                        overlay = new() { MediaProvider = () => new("Текущий трек", "Исполнитель", "Альбом", true) };
                        overlay.Display(new("music", "Музыка", new(false, "Выберите приложения или включите в них звук."))); break;
                    case 16:
                        Verify(overlay?.IsVisible == true, "Unavailable target feedback is visible", checks); Shot(overlay!, "unavailable");
                        overlay!.Display(new("music", "Яндекс Музыка", new(true, "Громкость", .38, false, ["Яндекс Музыка"]))); break;
                    case 17:
                        Verify(Find<TextBlock>(overlay!).Any(t => t.Text == "Текущий трек"), "Music volume feedback includes the song title", checks);
                        Shot(overlay!, "volume");
                        motionPhase = Find<OverlayMotionSurface>(overlay!).Single().Phase;
                        overlay!.Display(new("music", "Яндекс Музыка", new(true, "Громкость", .62, false, ["Яндекс Музыка"]))); break;
                    case 18:
                        var motion = Find<OverlayMotionSurface>(overlay!).Single();
                        Verify(!SystemParameters.ClientAreaAnimation || motion.Phase != motionPhase && motion.Energy > 0, "Light wave responds to the actual volume action", checks);
                        Shot(overlay!, "motion");
                        overlay!.Display(new("music", "Яндекс Музыка", new(true, "Звук выключен", .62, true), AudioFeedbackKind.Muted)); break;
                    case 19:
                        Shot(overlay!, "mute");
                        var oldTrack = new MediaTrack("Предыдущий трек", "Исполнитель", "Альбом", true);
                        overlay!.DisplayMedia(new(MediaCommand.SwitchNext, oldTrack, oldTrack, "Переключение трека"));
                        Verify(!Find<TextBlock>(overlay!).Any(t => t.Text == oldTrack.Title), "A pending track switch does not present stale metadata", checks);
                        overlay!.DisplayMedia(new(null, null, oldTrack, "Сейчас играет"));
                        overlay.DisplayMedia(new(MediaCommand.SwitchNext, oldTrack,
                            new("Новый трек с длинным названием", "Исполнитель", "", true, Position: TimeSpan.FromSeconds(72), Duration: TimeSpan.FromSeconds(214)), "Следующий трек", TrackChanged: true));
                        Verify(!Find<TextBlock>(overlay!).Any(t => t.Text == oldTrack.Title)
                            && Find<TextBlock>(overlay!).Any(t => t.Text == "Новый трек с длинным названием"),
                            "The first frame of switching uses the new title", checks);
                        Verify(overlay.Content is Border { Effect: null }, "The overlay has no external shadow", checks);
                        var card = overlay.CaptureCard();
                        var corner = new byte[4];
                        card.CopyPixels(new Int32Rect(0, 0, 1, 1), corner, 4, 0);
                        Verify(corner[3] == 0 && ((Border)overlay.Content).Margin == new Thickness(0),
                            "The card is clipped to a transparent rounded silhouette without a padded frame", checks);
                        Verify(Find<TrackSwitchCue>(overlay).Count() == 1, "Switching keeps the direction cue separate from artwork", checks);
                        overlay.RefreshMediaDetails(new("Новый трек с длинным названием", "Исполнитель", "Альбом", true,
                            Position: TimeSpan.FromSeconds(72), Duration: TimeSpan.FromSeconds(214)));
                        Verify(Find<TrackSwitchCue>(overlay).Count() == 1 && Find<TextBlock>(overlay).Any(t => t.Text == "Альбом"),
                            "Late album metadata fills the current card without replacing the switch cue", checks);
                        break;
                    case 20:
                        Verify(Find<TrackProgress>(overlay!).Any(p => p.Progress > 0), "Track overlay includes its available timeline", checks);
                        Shot(overlay!, "track");
                        overlay!.DisplaySelection(new([new("music", "Яндекс Музыка", .38, false, true), new("browser", "Браузер", .65, false, true)], "music", false)); break;
                    case 21:
                        overlay!.DisplaySelection(new([new("music", "Яндекс Музыка", .38, false, true), new("browser", "Браузер", .65, false, true)], "browser", false)); break;
                    case 22:
                        Verify(overlay!.IsVisible, "Application chooser stays visible before release", checks); Shot(overlay, "selection");
                        overlay.DisplaySelection(new([new("browser", "Браузер", .65, false, true)], "browser", true)); break;
                    case 23:
                        Verify(overlay!.IsVisible, "Application chooser confirms release", checks); Shot(overlay, "selected");
                        overlay.AnimationsEnabled = false;
                        overlay.Display(new("music", "Яндекс Музыка", new(true, "Громкость", .2, false, ["Яндекс Музыка"])));
                        Verify(Find<OverlayMotionSurface>(overlay).Single().Energy == 0, "Reduced motion clears the animated lighting", checks);
                        overlay.MediaProvider = () => lateTrack; overlay.SetPreviewPinned(true); break;
                    case 24: lateTrack = new("Позднее название трека", "Исполнитель", "", true); break;
                    case 25: break;
                    case 26: break;
                    case 27:
                        Verify(Find<TextBlock>(overlay!).Any(t => t.Text == "Позднее название трека"), "Pinned preview refreshes metadata that arrives after opening", checks);
                        overlay!.SetPreviewPinned(false);
                        overlay.Close(); overlay = null;
                        File.WriteAllText(report, JsonSerializer.Serialize(new { success = true, checks, applications = model.Applications.Count,
                            width = window.ActualWidth, height = window.ActualHeight }, SettingsStore.JsonOptions));
                        timer.Stop(); quit(); break;
                }
            }
            catch (Exception ex)
            {
                setup?.Close(); overlay?.Close();
                File.WriteAllText(report, JsonSerializer.Serialize(new { success = false, checks, error = ex.ToString() }, SettingsStore.JsonOptions));
                timer.Stop(); quit();
            }
        };
        timer.Start();
    }

    public static void Capture(Window window, string path, double dpi = 96)
    {
        window.UpdateLayout();
        var visual = window.WindowStyle == WindowStyle.None ? (FrameworkElement)window : (FrameworkElement)window.Content;
        var scale = dpi / 96;
        var image = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth * scale), (int)Math.Ceiling(visual.ActualHeight * scale), dpi, dpi, PixelFormats.Pbgra32);
        image.Render(visual);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(path); encoder.Save(file);
    }

    private static void Verify(bool result, string name, List<string> checks)
    {
        if (!result) throw new InvalidOperationException(name);
        checks.Add(name);
    }

    private static IEnumerable<T> Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var descendant in Find<T>(child)) yield return descendant;
        }
    }

    private static void Click(Window window, string label)
    {
        var button = Find<Button>(window).First(b => b.Content?.ToString() == label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
