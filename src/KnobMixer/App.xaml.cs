using System.Diagnostics;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KnobMixer.Services;
using KnobMixer.ViewModels;

namespace KnobMixer;

public partial class App : Application
{
    private Mutex? mutex;
    private EventWaitHandle? activation;
    private EventWaitHandle? shutdown;
    private MainViewModel? model;
    private MainWindow? window;
    private OverlayWindow? overlay;
    private System.Windows.Forms.NotifyIcon? tray;
    private bool exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.FirstOrDefault() == "--apply-portable-update")
        {
            Shutdown(ApplyPortableUpdate(e.Args) ? 0 : 1);
            return;
        }
        var backgroundStart = e.Args.Contains("--background") || PackageStartup.IsStartupActivation();
        if (e.Args.FirstOrDefault() == "--capture-motion" && e.Args.Length > 1)
        {
            try { ThemeService.Apply(AppTheme.Dark); MotionCapture.Record(e.Args[1], success => Shutdown(success ? 0 : 1), e.Args.Contains("--track")); }
            catch (Exception error) { File.WriteAllText(Path.ChangeExtension(e.Args[1], ".error.txt"), error.ToString()); Shutdown(1); }
            return;
        }
        if (e.Args.FirstOrDefault() == "--export-design-assets" && e.Args.Length > 1)
        {
            ThemeService.Apply(AppTheme.Light); DesignAssets.Export(e.Args[1], e.Args.Contains("--live-media")); Shutdown(); return;
        }
        if (e.Args.Contains("--remove-startup")) { SettingsStore.SetStartup(false, Environment.ProcessPath!); Shutdown(); return; }
        if (e.Args.Contains("--shutdown"))
        {
            if (EventWaitHandle.TryOpenExisting(@"Local\KnobMixer.Quit", out var quit)) { quit.Set(); quit.Dispose(); }
            var executable = Environment.ProcessPath;
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable)))
            {
                using (process)
                {
                    if (process.Id == Environment.ProcessId) continue;
                    try { if (process.MainModule?.FileName == executable) process.WaitForExit(5000); }
                    catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                }
            }
            Shutdown(); return;
        }
        var review = e.Args.Contains("--review");
        var smoke = e.Args.FirstOrDefault() == "--smoke-test";
        var instance = review ? "KnobMixer.Review" : smoke ? "KnobMixer.Smoke" : "KnobMixer";
        mutex = new(true, @"Local\" + instance, out var created);
        activation = new(false, EventResetMode.AutoReset, @"Local\" + instance + ".Show");
        shutdown = new(false, EventResetMode.AutoReset, @"Local\" + instance + ".Quit");
        if (!created) { if (!backgroundStart) activation.Set(); Shutdown(); return; }
        DispatcherUnhandledException += (_, error) =>
        {
            if (smoke)
            {
                if (e.Args.Length > 1) File.WriteAllText(e.Args[1], JsonSerializer.Serialize(new { success = false, error = error.Exception.ToString() }));
                error.Handled = true; Shutdown(1); return;
            }
            Log(error.Exception);
            error.Handled = true;
            MessageBox.Show("Действие не удалось выполнить. Повторите его или перезапустите KnobMixer.", "KnobMixer", MessageBoxButton.OK, MessageBoxImage.Warning);
        };
        var data = review ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KnobMixer.Review")
            : smoke ? Path.Combine(Path.GetTempPath(), "KnobMixer.Smoke") : null;
        var store = new SettingsStore(data);
        var settings = smoke ? new MixerSettings() : store.Load();
        if (PackageStartup.HasIdentity && !review && !smoke)
            settings = settings with { StartWithWindows = PackageStartup.GetEnabledAsync().GetAwaiter().GetResult() };
        if (!settings.SetupCompleted) settings = settings with { Enabled = false };
        if (review || smoke) settings = settings with { Enabled = false, SetupCompleted = true, StartWithWindows = false, YandexMediaKeys = false };
        ThemeService.Apply(settings.Theme, settings.Overlay.Accent);
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        { if (sender is Window loadedWindow) ThemeService.ApplyCaption(loadedWindow); }));
        model = new(store, settings, Dispatcher, review || smoke, !smoke, smoke);
        window = new(model); MainWindow = window;
        overlay = new() { MediaProvider = () => model.Media?.Current,
            ApplicationIconProvider = name => model.Applications.FirstOrDefault(a => a.Name == name)?.Icon,
            PreviewApplicationsProvider = () => model.Applications.Where(a => a.Available).OrderByDescending(a => model.Settings.ActiveVolumeTarget.Includes(a.Key))
                .Take(3).Select(a => new ApplicationChoice(a.Key, a.Name, a.Volume / 100, a.Muted, true, a.ExecutablePath)).ToArray() };
        overlay.ApplySettings(settings.Overlay);
        overlay.PlacementChanged += model.SetOverlayOffsets;
        overlay.PreviewRendered += model.UpdateOverlayPreview;
        void UpdatePreview() => overlay.SetPreviewPinned(window.IsVisible && window.WindowState != WindowState.Minimized && model.Page == 2 && model.LiveOverlayPreview);
        model.PreviewVisibilityChanged += UpdatePreview;
        window.IsVisibleChanged += (_, _) => UpdatePreview();
        window.StateChanged += (_, _) => UpdatePreview();
        model.OverlaySettingsChanged += value => overlay.ApplySettings(value);
        model.OverlayPreviewRequested += kind => { model.LiveOverlayPreview = true; UpdatePreview(); overlay.AnimationsEnabled = model.AnimateOverlay; overlay.Preview(kind, model.Media?.Current); };
        model.ThemeChanged += ThemeService.Apply;
        model.FeedbackReceived += feedback => { if (model.ShowOverlay) { overlay.EndPreview(); overlay.AnimationsEnabled = model.AnimateOverlay; overlay.Display(feedback); } };
        model.MediaFeedbackReceived += feedback => { if (OverlayEventPolicy.ShouldDisplayMedia(model.ShowOverlay, model.Settings.Overlay, feedback)) { overlay.EndPreview(); overlay.AnimationsEnabled = model.AnimateOverlay; overlay.DisplayMedia(feedback); } };
        model.MediaTrackDetailsReceived += overlay.RefreshMediaDetails;
        model.SelectionFeedbackReceived += selection => { overlay.EndPreview(); overlay.AnimationsEnabled = model.AnimateOverlay; overlay.DisplaySelection(selection); };
        CreateTray();
        if (!review && !smoke && !PackageStartup.HasIdentity) StartUpdates();
        var activationThread = new Thread(() =>
        {
            while (!exiting)
            {
                var signaled = WaitHandle.WaitAny([activation, shutdown]);
                if (!exiting) Dispatcher.BeginInvoke(signaled == 0 ? ShowMain : Quit);
            }
        }) { IsBackground = true, Name = "KnobMixer.Activation" };
        activationThread.Start();
        if (!backgroundStart || !settings.SetupCompleted) ShowMain();
        if (smoke)
        {
            var report = e.Args.Length > 1 ? e.Args[1] : Path.Combine(Path.GetTempPath(), "KnobMixer-smoke.json");
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                UiVerification.Run(window, model, overlay, report, Quit, e.Args.Contains("--store-screenshots") ? 144 : 96);
            };
            timer.Start();
        }
    }

    private void CreateTray()
    {
        if (model is null) return;
        var icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application;
        var version = typeof(App).Assembly.GetName().Version?.ToString(3);
        tray = new() { Icon = icon, Text = "KnobMixer " + version, Visible = true };
        tray.DoubleClick += (_, _) => Dispatcher.BeginInvoke(ShowMain);
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem("KnobMixer " + version) { Enabled = false });
        menu.Items.Add("Открыть KnobMixer", null, (_, _) => Dispatcher.BeginInvoke(ShowMain));
        menu.Items.Add("Настроить плашку", null, (_, _) => Dispatcher.BeginInvoke(() => { model.Page = 2; ShowMain(); }));
        var enabled = new System.Windows.Forms.ToolStripMenuItem("Крутилка включена") { Checked = model.Enabled };
        enabled.Click += (_, _) => { model.Enabled = !model.Enabled; enabled.Checked = model.Enabled; };
        menu.Items.Add(enabled);
        var restore = menu.Items.Add("Восстановить звук"); restore.Click += (_, _) => model.Controller.RestoreAll();
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Выйти", null, (_, _) => Dispatcher.BeginInvoke(Quit));
        tray.ContextMenuStrip = menu;
    }

    public void ShowMain()
    {
        if (window is null) return;
        window.Show(); if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal; window.Activate();
    }

    private static void Log(Exception exception)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KnobMixer");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "errors.log");
            if (File.Exists(path) && new FileInfo(path).Length > 524288) File.WriteAllText(path, "");
            File.AppendAllText(path, DateTime.Now.ToString("s") + " " + exception + Environment.NewLine);
        }
        catch (Exception) { }
    }

    public void Quit()
    {
        if (exiting) return;
        exiting = true;
        StopUpdates();
        model?.Dispose(); activation?.Set();
        if (window is not null) { window.AllowClose = true; window.Close(); }
        overlay?.Close(); tray?.Dispose(); Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        exiting = true;
        StopUpdates();
        model?.Dispose(); tray?.Dispose(); activation?.Set();
        mutex?.Dispose();
        base.OnExit(e);
    }
}
