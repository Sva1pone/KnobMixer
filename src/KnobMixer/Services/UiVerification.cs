using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KnobMixer.ViewModels;

namespace KnobMixer.Services;

public static class UiVerification
{
    public static void Run(MainWindow window, MainViewModel model, string report, Action quit)
    {
        List<string> checks = [];
        var step = 0;
        SetupWindow? setup = null;
        OverlayWindow? overlay = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            try
            {
                switch (step++)
                {
                    case 0:
                        Verify(window.IsLoaded, "WPF window loads", checks);
                        model.Search = "__no_matching_application__";
                        Verify(model.NoVisibleApplications, "Application search filters rows", checks);
                        model.Search = "";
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
                        if (model.Applications.Count > 0)
                        {
                            var app = model.Applications.FirstOrDefault(a => a.Key.Contains("ЯНДЕКС")) ?? model.Applications[0];
                            app.IsSelected = true;
                            Verify(model.Settings.ActiveGroup.Includes(app.Key), "App selection updates the audio configuration", checks);
                            Verify(model.AssignShortcut(new(0x4B, ShortcutModifiers.Control | ShortcutModifiers.Alt), false, app) is null,
                                "Application mute shortcut is configurable", checks);
                            model.AssignShortcut(new(), false, app);
                        }
                        model.ThemeIndex = 2; model.Page = 0;
                        break;
                    case 1: Capture(window, Path.ChangeExtension(report, ".dark.png")); model.Page = 1; break;
                    case 2: Capture(window, Path.ChangeExtension(report, ".shortcuts.png")); model.Page = 2; break;
                    case 3: Capture(window, Path.ChangeExtension(report, ".settings.png")); model.ThemeIndex = 1; model.Page = 3; break;
                    case 4:
                        Verify(Find<Button>(window).Any(b => b.Command == model.PreviewOverlayCommand), "Overlay preview controls are available", checks);
                        Capture(window, Path.ChangeExtension(report, ".appearance.png"));
                        model.OverlayWidth = 260; model.OverlayScale = 80; model.OverlayOffsetX = -45;
                        Verify(model.Settings.Overlay.Width == 260 && model.Settings.Overlay.ScalePercent == 80 && model.Settings.Overlay.OffsetX == -45,
                            "Fine overlay settings update configuration", checks);
                        model.ResetOverlayCommand.Execute(null);
                        model.Page = 0;
                        Capture(window, Path.ChangeExtension(report, ".light.png"));
                        Verify(!ThemeService.IsDark, "Light theme applies", checks);
                        model.ThemeIndex = 2;
                        Verify(ThemeService.IsDark, "Dark theme applies", checks);
                        foreach (var app in model.Applications.ToArray()) app.IsSelected = false;
                        model.AddApplication(Environment.ProcessPath!);
                        setup = new SetupWindow(model) { Owner = window };
                        setup.Show();
                        break;
                    case 5:
                        Verify(setup?.IsLoaded == true, "Setup wizard loads", checks);
                        Capture(setup!, Path.ChangeExtension(report, ".setup.png"));
                        Click(setup!, "Пропустить проверку");
                        break;
                    case 6:
                        Verify(Find<TextBlock>(setup!).Any(t => t.Text == "Выберите приложения"), "Setup offers application selection", checks);
                        Click(setup!, "Продолжить");
                        break;
                    case 7:
                        Verify(Find<TextBlock>(setup!).Any(t => t.Text == "Проверьте управление"), "Setup offers live control check", checks);
                        Click(setup!, "Начать пользоваться");
                        setup = null;
                        Verify(model.Settings.SetupCompleted, "Setup saves its completed state", checks);
                        overlay = new() { MediaProvider = () => new("Текущий трек", "Исполнитель", "Альбом", true) };
                        overlay.Display(new("music", "Музыка", new(false, "Нет доступных приложений. Выберите приложения или включите в них звук.")));
                        break;
                    case 8:
                        Verify(overlay?.IsVisible == true, "Overlay displays unavailable-target feedback", checks);
                        Capture(overlay!, Path.ChangeExtension(report, ".overlay.png"));
                        overlay!.Display(new("music", "Яндекс Музыка", new(true, "Громкость", .38, false, ["Яндекс Музыка"])));
                        break;
                    case 9:
                        Verify(Find<TextBlock>(overlay!).Any(t => t.Text == "Текущий трек"), "Volume overlay keeps the current song title visible", checks);
                        Capture(overlay!, Path.ChangeExtension(report, ".volume.png"));
                        overlay!.Display(new("music", "Яндекс Музыка", new(true, "Звук выключен", .38, true), AudioFeedbackKind.Muted));
                        break;
                    case 10:
                        Capture(overlay!, Path.ChangeExtension(report, ".mute.png"));
                        overlay!.DisplayMedia(new(MediaCommand.Next, new("Предыдущий трек", "Исполнитель", "Альбом", true),
                            new("Новый трек с длинным названием", "Исполнитель", "Альбом", true, Position: TimeSpan.FromSeconds(72), Duration: TimeSpan.FromSeconds(214)), "Следующий трек", TrackChanged: true));
                        break;
                    case 11:
                        Capture(overlay!, Path.ChangeExtension(report, ".track.png"));
                        overlay!.DisplaySelection(new([new("music", "Яндекс Музыка", .38, false, true), new("browser", "Браузер", .65, false, true)], "browser", false));
                        break;
                    case 12:
                        Capture(overlay!, Path.ChangeExtension(report, ".selection.png"));
                        Verify(overlay!.IsVisible, "Application chooser stays visible before modifier release", checks);
                        overlay.DisplaySelection(new([new("browser", "Браузер", .65, false, true)], "browser", true));
                        break;
                    case 13:
                        Capture(overlay!, Path.ChangeExtension(report, ".selected.png"));
                        Verify(overlay!.IsVisible, "Application chooser confirms the committed target", checks);
                        overlay.ApplySettings(new() { Width = 260, ScalePercent = 80, Anchor = OverlayAnchor.TopRight, OffsetX = -20 });
                        overlay.Preview("track", new("Длинное название текущего трека", "Исполнитель", "Альбом", true,
                            Position: TimeSpan.FromSeconds(72), Duration: TimeSpan.FromSeconds(214)));
                        break;
                    case 14:
                        Verify(Math.Abs(overlay!.Width - 232) < 1, "Overlay applies configured width and scale", checks);
                        Verify(Find<TextBlock>(overlay).Any(t => t.Text == "Длинное название текущего трека"), "Track overlay includes the actual title", checks);
                        Verify(Find<Controls.TrackProgress>(overlay).Any(p => p.Progress > 0), "Track overlay includes the available timeline", checks);
                        Capture(overlay, Path.ChangeExtension(report, ".compact.png"));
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

    public static void Capture(Window window, string path)
    {
        window.UpdateLayout();
        var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(window);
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
