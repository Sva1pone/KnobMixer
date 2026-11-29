using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using KnobMixer.Services;

namespace KnobMixer.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly SettingsStore store;
    private readonly Dispatcher dispatcher;
    private readonly DispatcherTimer saveTimer;
    private readonly DispatcherTimer keyTimer;
    private readonly ApplicationIcons icons = new();
    private readonly ControlCoordinator coordinator;
    private MixerSettings settings;
    private string search = "";
    private string status = "Выберите приложения для крутилки";

    private string selectionSummary = "Приложения не выбраны";
    private string lastInput = "Поверните крутилку или нажмите её";
    private bool onlySelected;
    private bool synchronizing;

    private int page;
    private int controlTab;
    private int overlayTab;
    private bool liveOverlayPreview = true;
    private bool overlayFineSettingsExpanded;
    public bool OverlayFineSettingsExpanded { get => overlayFineSettingsExpanded; set => Set(ref overlayFineSettingsExpanded, value); }
    private System.Windows.Media.ImageSource? overlayPreviewImage;
    public System.Windows.Media.ImageSource? OverlayPreviewImage { get => overlayPreviewImage; private set => Set(ref overlayPreviewImage, value); }
    public void UpdateOverlayPreview(System.Windows.Media.ImageSource image) => OverlayPreviewImage = image;
    private volatile bool disposed;
    public bool IsReview { get; }
    public AudioController Controller { get; }
    public YandexMediaController? Media { get; }
    public KeyboardRouter Keyboard { get; }
    public ObservableCollection<ApplicationItem> Applications { get; } = [];
    public ICollectionView ApplicationsView { get; }
    public IReadOnlyList<VolumeGroup> Groups => settings.Groups;
    public IReadOnlyList<ShortcutListItem> ApplicationShortcuts => settings.ApplicationShortcuts.Select(s => new ShortcutListItem(s,
        s.ApplicationName, s.Action == ShortcutAction.ToggleMute ? "Выключить / вернуть звук" : "Приглушить при удержании",
        ShortcutText.Format(s.Shortcut))).ToArray();
    public MixerSettings Settings => settings;
    public string SettingsPath => store.DirectoryPath;
    public string VersionLabel => "KnobMixer " + typeof(MainViewModel).Assembly.GetName().Version?.ToString(3);
    public string CurrentTargetName => settings.ActiveVolumeTarget.Name;
    public System.Windows.Media.ImageSource? CurrentTargetIcon => Applications.FirstOrDefault(a => settings.ActiveVolumeTarget.Includes(a.Key))?.Icon;
    public int OverlayThemeIndex { get => (int)settings.Overlay.Theme; set => UpdateOverlay(o => o with { Theme = (OverlayTheme)value }); }
    public int OverlayShapeIndex { get => (int)settings.Overlay.Shape; set => UpdateOverlay(o => o with { Shape = (OverlayShape)value }); }
    public sealed record ThemeColorOption(string Name, System.Windows.Media.Brush Swatch)
    {
        public ThemeColorOption(string name, OverlayAccent accent) : this(name,
            new System.Windows.Media.SolidColorBrush(OverlayPalette.From(new() { Theme = OverlayTheme.Dark, Accent = accent }).Accent)) { }
    }
    public IReadOnlyList<ThemeColorOption> ThemeColors { get; } =
        [new("Лавандовый", OverlayAccent.Lavender), new("Дымчато-синий", OverlayAccent.Blue),
         new("Пыльно-розовый", OverlayAccent.Rose), new("Мятный", OverlayAccent.Mint),
         new("Бирюзовый", OverlayAccent.Teal), new("Янтарный", OverlayAccent.Amber),
         new("Коралловый", OverlayAccent.Coral), new("Графитовый", OverlayAccent.Graphite)];
    public int ThemeColorIndex
    {
        get => (int)settings.Overlay.Accent;
        set { if (Enum.IsDefined((OverlayAccent)value)) UpdateOverlay(o => o with { Accent = (OverlayAccent)value }); }
    }
    public bool OverlayHints { get => settings.Overlay.ShowHints; set => UpdateOverlay(o => o with { ShowHints = value }); }
    public int OverlaySizeIndex
    {
        get => settings.Overlay.Width == 260 && settings.Overlay.ScalePercent == 90 ? 0
            : settings.Overlay.Width == 300 && settings.Overlay.ScalePercent == 100 ? 1
            : settings.Overlay.Width == 360 && settings.Overlay.ScalePercent == 110 ? 2 : 3;
        set
        {
            if (value == 3) { OverlayFineSettingsExpanded = true; return; }
            if (value == 0) UpdateOverlay(o => o with { Width = 260, ScalePercent = 90 });
            else if (value == 1) UpdateOverlay(o => o with { Width = 300, ScalePercent = 100 });
            else if (value == 2) UpdateOverlay(o => o with { Width = 360, ScalePercent = 110 });
        }
    }
    public bool SingleApplication => settings.TargetMode == VolumeTargetMode.Application;

    public string SelectionSummary { get => selectionSummary; private set => Set(ref selectionSummary, value); }
    public string Status { get => status; private set => Set(ref status, value); }
    public string LastInput { get => lastInput; private set => Set(ref lastInput, value); }
    public int Page { get => page; set { if (Set(ref page, value)) PreviewVisibilityChanged?.Invoke(); } }
    public int ControlTab { get => controlTab; set => Set(ref controlTab, value); }
    public int OverlayTab { get => overlayTab; set => Set(ref overlayTab, value); }
    public bool LiveOverlayPreview { get => liveOverlayPreview; set { if (Set(ref liveOverlayPreview, value)) PreviewVisibilityChanged?.Invoke(); } }
    public string KnobIncreaseLabel => ShortcutText.Format(settings.Knob.Increase);
    public string KnobDecreaseLabel => ShortcutText.Format(settings.Knob.Decrease);
    public string KnobMuteLabel => ShortcutText.Format(settings.Knob.Mute);
    public int KnobPressActionIndex
    {
        get => (int)settings.PressAction;
        set
        {
            if (value is 0 or 1 && value != KnobPressActionIndex)
                Change(settings with { PressAction = (KnobPressAction)value });
        }
    }
    public string KnobPressLabel => settings.PressAction == KnobPressAction.TogglePlayback
        ? "Нажатие — пауза или продолжение" : "Нажатие — выключить или вернуть звук";
    public string SeekBindingLabel => $"{ModifierLabel(settings.MediaNavigationModifier)} + поворот";
    public string SwitchBindingLabel => $"{ModifierLabel(settings.MediaSwitchingModifier)} + поворот";
    public string PauseBindingLabel => $"{ModifierLabel(settings.MediaSwitchingModifier)} + нажатие";
    public string CycleInstruction => $"Зажмите {ModifierLabel(settings.CycleModifier)} и поверните крутилку, чтобы указать, чем управлять.";
    public string Search { get => search; set { if (Set(ref search, value)) { ApplicationsView.Refresh(); Raise(nameof(NoVisibleApplications)); } } }
    public bool OnlySelected { get => onlySelected; set { if (Set(ref onlySelected, value)) { ApplicationsView.Refresh(); Raise(nameof(NoVisibleApplications)); } } }
    public bool NoVisibleApplications => ApplicationsView.IsEmpty;

    public string ActiveGroupId
    {
        get => settings.ActiveGroupId;
        set
        {
            if (string.IsNullOrEmpty(value) || value == settings.ActiveGroupId) return;
            Change(settings with { ActiveGroupId = value });
            RefreshSelection(); RaiseGroupProperties();
        }
    }
    public string GroupName
    {
        get => settings.ActiveGroup.Name;
        set { if (!string.IsNullOrWhiteSpace(value) && value != GroupName) { UpdateGroup(g => g with { Name = value }); Raise(nameof(Groups)); } }
    }
    public int StepPercent { get => settings.ActiveGroup.StepPercent; set { if (value != StepPercent) UpdateGroup(g => g with { StepPercent = Math.Clamp(value, 1, 100) }); } }
    public int PolicyIndex { get => (int)settings.ActiveGroup.Policy; set { if (value != PolicyIndex && value is >= 0 and <= 2) UpdateGroup(g => g with { Policy = (VolumePolicy)value }); } }
    public int DuckPercent { get => settings.ActiveGroup.DuckPercent; set { if (value != DuckPercent) UpdateGroup(g => g with { DuckPercent = Math.Clamp(value, 0, 100) }); } }
    public bool ExcludeSelected
    {
        get => settings.ActiveGroup.ExcludeSelected;
        set { if (value != ExcludeSelected) { UpdateGroup(g => g with { ExcludeSelected = value }); } }
    }
    public bool Enabled { get => settings.Enabled; set { if (value != Enabled) Change(settings with { Enabled = value }); } }
    public bool ShowOverlay { get => settings.ShowOverlay; set { if (value != ShowOverlay) Change(settings with { ShowOverlay = value }); } }
    public bool AnimateOverlay { get => settings.AnimateOverlay; set { if (value != AnimateOverlay) Change(settings with { AnimateOverlay = value }); } }
    public int OverlayWidth { get => settings.Overlay.Width; set => UpdateOverlay(o => o with { Width = value }); }
    public int OverlayScale { get => settings.Overlay.ScalePercent; set => UpdateOverlay(o => o with { ScalePercent = value }); }
    public int OverlayOpacity { get => settings.Overlay.OpacityPercent; set => UpdateOverlay(o => o with { OpacityPercent = value }); }
    public int OverlayAnchorIndex { get => (int)settings.Overlay.Anchor; set => UpdateOverlay(o => o with { Anchor = (OverlayAnchor)value }); }
    public int OverlayMonitorIndex { get => settings.Overlay.Monitor + 2; set => UpdateOverlay(o => o with { Monitor = value - 2 }); }
    public IReadOnlyList<string> OverlayMonitors => new[] { "Основной экран", "Экран активного окна" }
        .Concat(System.Windows.Forms.Screen.AllScreens.Select((s, i) => $"Экран {i + 1} · {s.Bounds.Width} × {s.Bounds.Height}")).ToArray();
    public int OverlayMargin { get => settings.Overlay.EdgeMargin; set => UpdateOverlay(o => o with { EdgeMargin = value }); }
    public int OverlayOffsetX { get => settings.Overlay.OffsetX; set => UpdateOverlay(o => o with { OffsetX = value }); }
    public int OverlayOffsetY { get => settings.Overlay.OffsetY; set => UpdateOverlay(o => o with { OffsetY = value }); }
    public double OverlayVolumeSeconds { get => settings.Overlay.VolumeSeconds; set => UpdateOverlay(o => o with { VolumeSeconds = value }); }
    public double OverlayTrackSeconds { get => settings.Overlay.TrackSeconds; set => UpdateOverlay(o => o with { TrackSeconds = value }); }
    public bool OverlayArtwork { get => settings.Overlay.ShowArtwork; set => UpdateOverlay(o => o with { ShowArtwork = value }); }
    public bool OverlayAlbum { get => settings.Overlay.ShowAlbum; set => UpdateOverlay(o => o with { ShowAlbum = value }); }
    public bool OverlayPrevious { get => settings.Overlay.ShowPreviousTrack; set => UpdateOverlay(o => o with { ShowPreviousTrack = value }); }
    public bool OverlayTimeline { get => settings.Overlay.ShowTimeline; set => UpdateOverlay(o => o with { ShowTimeline = value }); }
    public bool OverlayTrackOnVolume { get => settings.Overlay.ShowTrackOnVolume; set => UpdateOverlay(o => o with { ShowTrackOnVolume = value }); }
    public bool OverlayAutomaticTracks { get => settings.Overlay.ShowAutomaticTrackChanges; set => UpdateOverlay(o => o with { ShowAutomaticTrackChanges = value }); }
    public int OverlayMotionIntensity { get => settings.Overlay.MotionIntensityPercent; set => UpdateOverlay(o => o with { MotionIntensityPercent = value }); }
    public bool YandexMediaKeys { get => settings.YandexMediaKeys; set { if (value != YandexMediaKeys) Change(settings with { YandexMediaKeys = value }); } }
    public bool ApplicationCycling { get => settings.ApplicationCycling; set { if (value != ApplicationCycling) Change(settings with { ApplicationCycling = value }); } }
    public ObservableCollection<KnownApplication> MediaNavigationTargets { get; } =
        [new("", "Текущее приложение"), new(MediaNavigationTarget.WindowsPhotosKey, "Фотографии Windows")];
    public bool MediaNavigationEnabled
    {
        get => settings.MediaNavigationEnabled;
        set { if (value != MediaNavigationEnabled) Change(settings with { MediaNavigationEnabled = value }); }
    }
    public bool MediaSwitchingEnabled
    {
        get => settings.MediaSwitchingEnabled;
        set { if (value != MediaSwitchingEnabled) Change(settings with { MediaSwitchingEnabled = value }); }
    }
    public string MediaNavigationTargetKey
    {
        get => settings.MediaNavigationTargetKey;
        set { if (value is not null && value != MediaNavigationTargetKey) Change(settings with { MediaNavigationTargetKey = value }); }
    }
    public int MediaNavigationModifierIndex
    {
        get => ModifierIndex(settings.MediaNavigationModifier);
        set
        {
            if (value is < 0 or > 2 || value == MediaNavigationModifierIndex) return;
            var modifier = ModifierAt(value);
            Change(settings with
            {
                MediaNavigationModifier = modifier,
                CycleModifier = ApplicationCycling && modifier == settings.CycleModifier ? settings.MediaNavigationModifier : settings.CycleModifier,
                MediaSwitchingModifier = MediaSwitchingEnabled && modifier == settings.MediaSwitchingModifier
                    ? settings.MediaNavigationModifier : settings.MediaSwitchingModifier
            });
        }
    }
    public int MediaSwitchingModifierIndex
    {
        get => ModifierIndex(settings.MediaSwitchingModifier);
        set
        {
            if (value is < 0 or > 2 || value == MediaSwitchingModifierIndex) return;
            var modifier = ModifierAt(value);
            Change(settings with
            {
                MediaSwitchingModifier = modifier,
                CycleModifier = ApplicationCycling && modifier == settings.CycleModifier ? settings.MediaSwitchingModifier : settings.CycleModifier,
                MediaNavigationModifier = MediaNavigationEnabled && modifier == settings.MediaNavigationModifier
                    ? settings.MediaSwitchingModifier : settings.MediaNavigationModifier
            });
        }
    }
    public int CycleModifierIndex
    {
        get => ModifierIndex(settings.CycleModifier);
        set
        {
            if (value is < 0 or > 2 || value == CycleModifierIndex) return;
            var modifier = ModifierAt(value);
            Change(settings with
            {
                CycleModifier = modifier,
                MediaNavigationModifier = MediaNavigationEnabled && modifier == settings.MediaNavigationModifier ? settings.CycleModifier : settings.MediaNavigationModifier,
                MediaSwitchingModifier = MediaSwitchingEnabled && modifier == settings.MediaSwitchingModifier ? settings.CycleModifier : settings.MediaSwitchingModifier
            });
        }
    }
    private static int ModifierIndex(ShortcutModifiers modifier) => modifier == ShortcutModifiers.Control ? 0 : modifier == ShortcutModifiers.Alt ? 1 : 2;
    private static string ModifierLabel(ShortcutModifiers modifier) => modifier == ShortcutModifiers.Control ? "Ctrl" : modifier == ShortcutModifiers.Alt ? "Alt" : "Shift";
    private static ShortcutModifiers ModifierAt(int index) => index == 0 ? ShortcutModifiers.Control : index == 1 ? ShortcutModifiers.Alt : ShortcutModifiers.Shift;
    public bool StartWithWindows
    {
        get => settings.StartWithWindows;
        set
        {
            if (value == StartWithWindows) return;
            try
            {
                var actual = value;
                if (!IsReview && PackageStartup.HasIdentity)
                    actual = PackageStartup.SetEnabledAsync(value).GetAwaiter().GetResult();
                else if (!IsReview)
                    SettingsStore.SetStartup(value, Environment.ProcessPath!);

                Change(settings with { StartWithWindows = actual });
                if (actual != value) Status = "Настройку автозапуска можно изменить в параметрах Windows.";
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.Runtime.InteropServices.COMException or InvalidOperationException)
            { Status = "Не удалось изменить автозапуск. Проверьте разрешения Windows."; Raise(); }
        }
    }
    public bool CheckForUpdatesAutomatically
    {
        get => settings.CheckForUpdatesAutomatically;
        set { if (value != CheckForUpdatesAutomatically) Change(settings with { CheckForUpdatesAutomatically = value }); }
    }
    private bool updatesAvailable;
    public bool UpdatesAvailable { get => updatesAvailable; set => Set(ref updatesAvailable, value); }
    private string updateStatus = "";
    public string UpdateStatus { get => updateStatus; set => Set(ref updateStatus, value); }
    private GitHubUpdate? availableUpdate;
    public GitHubUpdate? AvailableUpdate
    {
        get => availableUpdate;
        set { if (Set(ref availableUpdate, value)) Raise(nameof(UpdateReady)); }
    }
    public bool UpdateReady => AvailableUpdate is not null;
    private bool updateBusy;
    public bool UpdateBusy
    {
        get => updateBusy;
        set { if (Set(ref updateBusy, value)) CommandManager.InvalidateRequerySuggested(); }
    }
    public RelayCommand CheckUpdatesCommand { get; }
    public RelayCommand InstallUpdateCommand { get; }
    public event Action? CheckUpdatesRequested;
    public event Action? InstallUpdateRequested;
    public int ThemeIndex
    {
        get => (int)settings.Theme;
        set { if (value is >= 0 and <= 2 && value != ThemeIndex) { Change(settings with { Theme = (AppTheme)value }); ThemeChanged?.Invoke(settings.Theme, settings.Overlay.Accent); } }
    }
    public string PolicyExample => PolicyIndex switch
    {
        0 => $"20% и 60% → {Math.Min(100, 20 + StepPercent)}% и {Math.Min(100, 20 + StepPercent)}%",
        1 => $"20% и 60% → {Math.Min(100, 20 + StepPercent)}% и {Math.Min(100, 60 + StepPercent)}%",
        _ => "При разных уровнях громкость не изменится"
    };
    public string MuteShortcutLabel => ShortcutText.Format(settings.ActiveGroup.MuteShortcut);
    public string DuckShortcutLabel => ShortcutText.Format(settings.ActiveGroup.DuckShortcut);



    public RelayCommand IncreaseCommand { get; }
    public RelayCommand DecreaseCommand { get; }

    public RelayCommand TestKnobPressCommand { get; }
    public RelayCommand AddGroupCommand { get; }
    public RelayCommand RemoveGroupCommand { get; }
    public RelayCommand AddApplicationCommand { get; }
    public RelayCommand AssignMuteCommand { get; }
    public RelayCommand AssignDuckCommand { get; }
    public RelayCommand AssignApplicationCommand { get; }
    public RelayCommand RemoveApplicationShortcutCommand { get; }
    public RelayCommand SetupCommand { get; }

    public RelayCommand OpenSettingsFolderCommand { get; }
    public RelayCommand OpenRepositoryCommand { get; }
    public RelayCommand UseGroupCommand { get; }
    public RelayCommand PreviewOverlayCommand { get; }
    public RelayCommand ResetOverlayCommand { get; }
    public RelayCommand OpenControlCommand { get; }
    public RelayCommand OpenOverlayCommand { get; }
    public RelayCommand OpenPreferencesCommand { get; }
    public event Action<Feedback>? FeedbackReceived;
    public event Action<MediaFeedback>? MediaFeedbackReceived;
    public event Action<MediaTrack>? MediaTrackDetailsReceived;
    public event Action<ApplicationSelection>? SelectionFeedbackReceived;
    public event Action<AppTheme, OverlayAccent>? ThemeChanged;
    public event Action<OverlaySettings>? OverlaySettingsChanged;
    public event Action<string>? OverlayPreviewRequested;
    public event Action? PreviewVisibilityChanged;
    public event Action? SetupRequested;
    public event Action<bool, ApplicationItem?>? ShortcutRequested;
    public event Func<string?>? GroupNameRequested;
    public event Func<bool>? GroupRemovalRequested;
    public event Action? ApplicationFileRequested;
    public event Action<ControlInput>? SetupInput;
    public event Action<Shortcut>? ShortcutCaptured;

    public MainViewModel(SettingsStore store, MixerSettings settings, Dispatcher dispatcher, bool isReview, bool initializeMedia = true, bool injectedInputOnly = false)
    {
        this.store = store; this.settings = settings.Normalize(); this.dispatcher = dispatcher; IsReview = isReview;
        ApplicationsView = CollectionViewSource.GetDefaultView(Applications);
        ApplicationsView.Filter = item => item is ApplicationItem app && (!OnlySelected || app.IsSelected)
            && (string.IsNullOrWhiteSpace(Search) || app.Name.Contains(Search, StringComparison.CurrentCultureIgnoreCase)
                || app.ProcessName.Contains(Search, StringComparison.OrdinalIgnoreCase));
        ApplicationsView.SortDescriptions.Add(new(nameof(ApplicationItem.Name), ListSortDirection.Ascending));
        Controller = new(this.settings);
        if (initializeMedia)
        {
            Media = new();
            Media.FeedbackReady += feedback => { if (!disposed && !dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => MediaFeedbackReceived?.Invoke(feedback)); };
            Media.TrackDetailsReady += details => { if (!disposed && !dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => MediaTrackDetailsReceived?.Invoke(details)); };
        }
        coordinator = new(Controller, Media);
        Controller.StateChanged += state => { if (!disposed && !dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => UpdateState(state)); };
        Controller.FeedbackReady += feedback => { if (!disposed && !dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => FeedbackReceived?.Invoke(feedback)); };
        Controller.SelectionReady += selection => { if (!disposed && !dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => SelectionFeedbackReceived?.Invoke(selection)); };
        Keyboard = new(this.settings, action => dispatcher.BeginInvoke(action), injectedInputOnly);
        Keyboard.InputReceived += HandleInput;
        saveTimer = new(TimeSpan.FromMilliseconds(450), DispatcherPriority.Background, (_, _) => Save(), dispatcher);
        saveTimer.Stop();
        keyTimer = new(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Keyboard.ReleaseMissingKeys(), dispatcher);
        IncreaseCommand = new(_ => Controller.ChangeVolume(1));
        DecreaseCommand = new(_ => Controller.ChangeVolume(-1));

        TestKnobPressCommand = new(_ => coordinator.Dispatch(new(KeyboardRouter.PressInput(this.settings.PressAction))));
        AddGroupCommand = new(_ => AddGroup());
        RemoveGroupCommand = new(_ => RemoveGroup(), _ => Groups.Count > 1);
        AddApplicationCommand = new(_ => ApplicationFileRequested?.Invoke());
        AssignMuteCommand = new(_ => ShortcutRequested?.Invoke(false, null));
        AssignDuckCommand = new(_ => ShortcutRequested?.Invoke(true, null));
        AssignApplicationCommand = new(app =>
        {
            if (app is ApplicationItem application) ShortcutRequested?.Invoke(false, application);
        }, app => app is ApplicationItem);
        RemoveApplicationShortcutCommand = new(value =>
        {
            if (value is ShortcutListItem item)
            {
                if (item.Binding.Action == ShortcutAction.ToggleMute) Controller.ClearApplicationMute(item.Binding.ApplicationKey);
                else Controller.EndDuck("app:" + item.Binding.Id);
                Change(this.settings with { ApplicationShortcuts = this.settings.ApplicationShortcuts.Where(s => s.Id != item.Binding.Id).ToList() });
            }
        });
        SetupCommand = new(_ => SetupRequested?.Invoke());
        CheckUpdatesCommand = new(_ => CheckUpdatesRequested?.Invoke(), _ => !UpdateBusy);
        InstallUpdateCommand = new(_ => InstallUpdateRequested?.Invoke(), _ => !UpdateBusy && UpdateReady);

        OpenSettingsFolderCommand = new(_ => { Directory.CreateDirectory(store.DirectoryPath); Open(store.DirectoryPath); });
        OpenRepositoryCommand = new(_ => Open("https://github.com/Sva1pone/KnobMixer"));
        UseGroupCommand = new(_ => Controller.UseGroup());
        PreviewOverlayCommand = new(kind => OverlayPreviewRequested?.Invoke(kind as string ?? "volume"));
        ResetOverlayCommand = new(_ => UpdateOverlay(overlay => new() { Accent = overlay.Accent }));
        OpenControlCommand = new(_ => { ControlTab = 0; Page = 1; if (!this.settings.SetupCompleted) SetupRequested?.Invoke(); });
        OpenOverlayCommand = new(_ => Page = 2);
        OpenPreferencesCommand = new(_ => Page = 3);
        UpdateKnownApplications(this.settings.KnownApplications);
        RefreshSelection();
        if (store.LoadWarning is not null) Status = store.LoadWarning;
    }

    private static void Open(string path) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });

    private void Change(MixerSettings value)
    {
        settings = value.Normalize();
        Keyboard.UpdateSettings(settings);
        Controller.UpdateSettings(settings);
        saveTimer.Stop(); saveTimer.Start();
        foreach (var property in new[] { nameof(Enabled), nameof(ShowOverlay), nameof(AnimateOverlay), nameof(YandexMediaKeys),
            nameof(MediaNavigationEnabled), nameof(MediaNavigationModifierIndex), nameof(MediaNavigationTargetKey),
            nameof(MediaSwitchingEnabled), nameof(MediaSwitchingModifierIndex),
            nameof(SeekBindingLabel), nameof(SwitchBindingLabel), nameof(PauseBindingLabel),
            nameof(CheckForUpdatesAutomatically),
            nameof(ApplicationCycling), nameof(CycleModifierIndex), nameof(StartWithWindows), nameof(ThemeIndex), nameof(ApplicationShortcuts), nameof(CurrentTargetName), nameof(SingleApplication),
            nameof(KnobIncreaseLabel), nameof(KnobDecreaseLabel), nameof(KnobMuteLabel), nameof(KnobPressActionIndex), nameof(KnobPressLabel), nameof(CycleInstruction) }) Raise(property);
        UpdateSummary();
    }

    private void UpdateGroup(Func<VolumeGroup, VolumeGroup> update)
    {
        Change(settings with { Groups = Groups.Select(g => g.Id == ActiveGroupId ? update(g) : g).ToList() });
        RaiseGroupProperties();
    }

    private void UpdateOverlay(Func<OverlaySettings, OverlaySettings> update)
    {
        var value = update(settings.Overlay).Normalize();
        if (value == settings.Overlay) return;
        var colorChanged = value.Accent != settings.Overlay.Accent;
        Change(settings with { Overlay = value });
        foreach (var property in new[] { nameof(OverlayWidth), nameof(OverlayScale), nameof(OverlayOpacity), nameof(OverlayAnchorIndex),
            nameof(OverlayMonitorIndex), nameof(OverlayMargin), nameof(OverlayOffsetX), nameof(OverlayOffsetY), nameof(OverlayVolumeSeconds),
            nameof(OverlayTrackSeconds), nameof(OverlayArtwork), nameof(OverlayAlbum), nameof(OverlayPrevious), nameof(OverlayTimeline), nameof(OverlayTrackOnVolume),
            nameof(OverlayAutomaticTracks), nameof(OverlayMotionIntensity), nameof(OverlayThemeIndex), nameof(OverlayShapeIndex),
            nameof(ThemeColorIndex), nameof(OverlayHints), nameof(OverlaySizeIndex) }) Raise(property);
        if (colorChanged) ThemeChanged?.Invoke(settings.Theme, value.Accent);
        OverlaySettingsChanged?.Invoke(value);
    }

    public void SetOverlayOffsets(int x, int y) => UpdateOverlay(o => o with { OffsetX = x, OffsetY = y });

    private void RaiseGroupProperties()
    {
        foreach (var property in new[] { nameof(ActiveGroupId), nameof(GroupName), nameof(StepPercent), nameof(PolicyIndex), nameof(PolicyExample),
            nameof(DuckPercent), nameof(ExcludeSelected), nameof(MuteShortcutLabel), nameof(DuckShortcutLabel) }) Raise(property);
    }

    private void UpdateState(ControllerState state)
    {
        if (disposed) return;

        if (settings.TargetMode != state.TargetMode || settings.FocusedApplicationKey != state.FocusedApplicationKey
            || settings.FocusedApplicationName != state.FocusedApplicationName)
        {
            settings = settings with { TargetMode = state.TargetMode, FocusedApplicationKey = state.FocusedApplicationKey, FocusedApplicationName = state.FocusedApplicationName };
            saveTimer.Stop(); saveTimer.Start();
            Raise(nameof(CurrentTargetName)); Raise(nameof(SingleApplication));
        }
        var fresh = state.Sessions.Select(s => new KnownApplication(s.ApplicationKey, s.ApplicationName, s.ExecutablePath)).DistinctBy(a => a.Key).ToArray();
        var known = settings.KnownApplications.Concat(fresh).DistinctBy(a => a.Key, StringComparer.OrdinalIgnoreCase).ToList();
        if (known.Count != settings.KnownApplications.Count)
        {
            settings = settings with { KnownApplications = known };
            saveTimer.Stop(); saveTimer.Start();
        }
        UpdateKnownApplications(known);
        foreach (var app in Applications) app.Update(state.Sessions.Where(s => s.ApplicationKey.Equals(app.Key, StringComparison.OrdinalIgnoreCase)).ToArray());
        Status = state.Status;

        UpdateSummary();
    }

    private void UpdateKnownApplications(IEnumerable<KnownApplication> applications)
    {
        foreach (var app in applications)
        {
            if (Applications.Any(a => a.Key.Equals(app.Key, StringComparison.OrdinalIgnoreCase))) continue;
            var item = new ApplicationItem(app, icons.Get(app.ExecutablePath));
            item.SelectionChanged += selected =>
            {
                if (synchronizing) return;
                var keys = Applications.Where(a => a.IsSelected).Select(a => a.Key).ToList();
                UpdateGroup(g => g with { Applications = keys });
                ApplicationsView.Refresh(); Raise(nameof(NoVisibleApplications));
            };
            Applications.Add(item);
            if (!new MediaNavigationTarget(app.Key, app.Name).IsWindowsPhotos) MediaNavigationTargets.Add(app);
        }
        RefreshSelection();
        Raise(nameof(NoVisibleApplications));
    }

    private void RefreshSelection()
    {
        synchronizing = true;
        try { foreach (var app in Applications) app.IsSelected = settings.ActiveGroup.Applications.Contains(app.Key, StringComparer.OrdinalIgnoreCase); }
        finally { synchronizing = false; }
        ApplicationsView.Refresh(); UpdateSummary();
    }

    private void UpdateSummary()
    {
        var selected = Applications.Where(a => settings.ActiveVolumeTarget.Includes(a.Key)).ToArray();


        SelectionSummary = selected.Length == 0 ? "Приложения не выбраны" : string.Join(", ", selected.Select(a => a.Name));
        Raise(nameof(CurrentTargetIcon));
    }

    private void HandleInput(ControlInput input)
    {
        var mediaCommand = input.Kind switch
        {
            ControlInputKind.NavigateMedia => input.Direction > 0 ? MediaCommand.NavigateForward : MediaCommand.NavigateBackward,
            ControlInputKind.SwitchMedia => input.Direction > 0 ? MediaCommand.SwitchNext : MediaCommand.SwitchPrevious,
            ControlInputKind.ToggleSelectedPlayback => MediaCommand.ToggleSelectedPlayback,
            _ => (MediaCommand?)null
        };
        if (mediaCommand is { } command)
        {
            Media?.Request(command, settings.GetMediaNavigationTarget());
            LastInput = input.Direction == 0 ? "Медиа: пауза / продолжение" : input.Direction > 0 ? "Медиа: вперёд" : "Медиа: назад";
            return;
        }
        if (coordinator.Dispatch(input))
        {
            LastInput = input.Kind switch
            {
                ControlInputKind.VolumeUp => "Крутилка: громче",
                ControlInputKind.VolumeDown => "Крутилка: тише",
                ControlInputKind.ToggleMute => "Крутилка: mute",
                _ => "Горячая клавиша: " + (input.Kind == ControlInputKind.DuckStart ? "приглушение" : "управление звуком")
            };
            return;
        }
        switch (input.Kind)
        {
            case ControlInputKind.Learned: SetupInput?.Invoke(input); break;
            case ControlInputKind.Captured: if (input.Shortcut is not null) ShortcutCaptured?.Invoke(input.Shortcut); break;
        }
    }

    private void AddGroup()
    {
        var name = GroupNameRequested?.Invoke();
        if (string.IsNullOrWhiteSpace(name)) return;
        var group = new VolumeGroup { Name = name };
        Change(settings with { Groups = [.. Groups, group], ActiveGroupId = group.Id });
        Raise(nameof(Groups)); RefreshSelection(); RaiseGroupProperties();
    }

    private void RemoveGroup()
    {
        if (Groups.Count <= 1 || GroupRemovalRequested?.Invoke() != true) return;
        Controller.RestoreAll();
        var remaining = Groups.Where(g => g.Id != ActiveGroupId).ToList();
        Change(settings with { Groups = remaining, ActiveGroupId = remaining[0].Id });
        Raise(nameof(Groups)); RefreshSelection(); RaiseGroupProperties();
    }

    public void AddApplication(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var known = new KnownApplication(Path.GetFileName(path).ToUpperInvariant(), name, path);
        Change(settings with { KnownApplications = settings.KnownApplications.Where(a => a.Key != known.Key).Append(known).ToList() });
        UpdateKnownApplications(settings.KnownApplications);
        Applications.First(a => a.Key == known.Key).IsSelected = true;
    }

    public string? AssignShortcut(Shortcut shortcut, bool duck, ApplicationItem? app)
    {
        var result = ShortcutAssignments.Assign(settings, shortcut, ActiveGroupId, duck, app?.Key, app?.Name);
        if (result.Error is not null) return result.Error;
        Change(result.Settings); RaiseGroupProperties();
        return null;
    }

    public void CompleteSetup()
    {
        Keyboard.Learning = false;
        Change(settings with { SetupCompleted = true, Enabled = true });
        if (!IsReview && !PackageStartup.HasIdentity) SettingsStore.SetStartup(StartWithWindows, Environment.ProcessPath!);
        Save();
    }

    public void ConfigureKnob(KnobBinding binding)
    {
        if (binding.IsValid) Change(settings with { Knob = binding });
    }

    private void Save()
    {
        saveTimer.Stop();
        try { store.Save(settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status = "Не удалось сохранить настройки. Проверьте доступ к папке настроек."; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Keyboard.Dispose(); Media?.Dispose(); Controller.Dispose(); keyTimer.Stop(); Save();
    }
}

public sealed record ShortcutListItem(ApplicationShortcut Binding, string Name, string Action, string Keys);
