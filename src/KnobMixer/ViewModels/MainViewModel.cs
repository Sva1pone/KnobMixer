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
    private MixerSettings settings;
    private string search = "";
    private string status = "Выберите приложения для крутилки";
    private string groupVolume = "—";
    private string selectionSummary = "Приложения не выбраны";
    private string lastInput = "Поверните крутилку или нажмите её";
    private bool onlySelected;
    private bool synchronizing;
    private ControllerState? lastState;
    private int page;
    private volatile bool disposed;
    public bool IsReview { get; }
    public AudioController Controller { get; }
    public KeyboardRouter Keyboard { get; }
    public ObservableCollection<ApplicationItem> Applications { get; } = [];
    public ICollectionView ApplicationsView { get; }
    public IReadOnlyList<VolumeGroup> Groups => settings.Groups;
    public IReadOnlyList<ShortcutListItem> ApplicationShortcuts => settings.ApplicationShortcuts.Select(s => new ShortcutListItem(s,
        s.ApplicationName, s.Action == ShortcutAction.ToggleMute ? "Выключить / вернуть звук" : "Приглушить при удержании",
        ShortcutText.Format(s.Shortcut))).ToArray();
    public MixerSettings Settings => settings;
    public string SettingsPath => store.DirectoryPath;
    public string GroupVolume { get => groupVolume; private set => Set(ref groupVolume, value); }
    public string SelectionSummary { get => selectionSummary; private set => Set(ref selectionSummary, value); }
    public string Status { get => status; private set => Set(ref status, value); }
    public string LastInput { get => lastInput; private set => Set(ref lastInput, value); }
    public int Page { get => page; set => Set(ref page, value); }
    public string Search { get => search; set { if (Set(ref search, value)) { ApplicationsView.Refresh(); Raise(nameof(NoVisibleApplications)); } } }
    public bool OnlySelected { get => onlySelected; set { if (Set(ref onlySelected, value)) { ApplicationsView.Refresh(); Raise(nameof(NoVisibleApplications)); } } }
    public bool NoVisibleApplications => ApplicationsView.IsEmpty;
    public string SelectionLabel => ExcludeSelected ? "Исключить из управления" : "Управлять крутилкой";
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
        set { if (value != ExcludeSelected) { UpdateGroup(g => g with { ExcludeSelected = value }); Raise(nameof(SelectionLabel)); } }
    }
    public bool Enabled { get => settings.Enabled; set { if (value != Enabled) Change(settings with { Enabled = value }); } }
    public bool ShowOverlay { get => settings.ShowOverlay; set { if (value != ShowOverlay) Change(settings with { ShowOverlay = value }); } }
    public bool StartWithWindows
    {
        get => settings.StartWithWindows;
        set
        {
            if (value == StartWithWindows) return;
            try
            {
                if (!IsReview) SettingsStore.SetStartup(value, Environment.ProcessPath!);
                Change(settings with { StartWithWindows = value });
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            { Status = "Не удалось изменить автозапуск. Проверьте разрешения Windows."; Raise(); }
        }
    }
    public int ThemeIndex
    {
        get => (int)settings.Theme;
        set { if (value is >= 0 and <= 2 && value != ThemeIndex) { Change(settings with { Theme = (AppTheme)value }); ThemeChanged?.Invoke(settings.Theme); } }
    }
    public string PolicyExample => PolicyIndex switch
    {
        0 => $"20% и 60% → {Math.Min(100, 20 + StepPercent)}% и {Math.Min(100, 20 + StepPercent)}%",
        1 => $"20% и 60% → {Math.Min(100, 20 + StepPercent)}% и {Math.Min(100, 60 + StepPercent)}%",
        _ => "При разных уровнях громкость не изменится"
    };
    public string MuteShortcutLabel => ShortcutText.Format(settings.ActiveGroup.MuteShortcut);
    public string DuckShortcutLabel => ShortcutText.Format(settings.ActiveGroup.DuckShortcut);
    public bool GroupMuted => lastState?.MutedTargets.Contains("mute:" + ActiveGroupId) ?? false;
    public string MuteButtonText => GroupMuted ? "Вернуть звук" : "Выключить звук группы";
    public string EnabledLabel => Enabled ? "Крутилка включена" : "Обычная громкость Windows";
    public RelayCommand IncreaseCommand { get; }
    public RelayCommand DecreaseCommand { get; }
    public RelayCommand MuteCommand { get; }
    public RelayCommand AddGroupCommand { get; }
    public RelayCommand RemoveGroupCommand { get; }
    public RelayCommand AddApplicationCommand { get; }
    public RelayCommand AssignMuteCommand { get; }
    public RelayCommand AssignDuckCommand { get; }
    public RelayCommand AssignApplicationCommand { get; }
    public RelayCommand RemoveApplicationShortcutCommand { get; }
    public RelayCommand SetupCommand { get; }
    public RelayCommand RestoreCommand { get; }
    public RelayCommand OpenSettingsFolderCommand { get; }
    public RelayCommand OpenRepositoryCommand { get; }
    public event Action<Feedback>? FeedbackReceived;
    public event Action<AppTheme>? ThemeChanged;
    public event Action? SetupRequested;
    public event Action<bool, ApplicationItem?>? ShortcutRequested;
    public event Func<string?>? GroupNameRequested;
    public event Func<bool>? GroupRemovalRequested;
    public event Action? ApplicationFileRequested;
    public event Action<ControlInput>? SetupInput;
    public event Action<Shortcut>? ShortcutCaptured;

    public MainViewModel(SettingsStore store, MixerSettings settings, Dispatcher dispatcher, bool isReview)
    {
        this.store = store; this.settings = settings.Normalize(); this.dispatcher = dispatcher; IsReview = isReview;
        ApplicationsView = CollectionViewSource.GetDefaultView(Applications);
        ApplicationsView.Filter = item => item is ApplicationItem app && (!OnlySelected || app.IsSelected)
            && (string.IsNullOrWhiteSpace(Search) || app.Name.Contains(Search, StringComparison.CurrentCultureIgnoreCase)
                || app.ProcessName.Contains(Search, StringComparison.OrdinalIgnoreCase));
        ApplicationsView.SortDescriptions.Add(new(nameof(ApplicationItem.Name), ListSortDirection.Ascending));
        Controller = new(this.settings);
        Controller.StateChanged += state => { if (!disposed && !dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => UpdateState(state)); };
        Controller.FeedbackReady += feedback => { if (!disposed && !dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => FeedbackReceived?.Invoke(feedback)); };
        Keyboard = new(this.settings, action => dispatcher.BeginInvoke(action));
        Keyboard.InputReceived += HandleInput;
        saveTimer = new(TimeSpan.FromMilliseconds(450), DispatcherPriority.Background, (_, _) => Save(), dispatcher);
        saveTimer.Stop();
        keyTimer = new(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Keyboard.ReleaseMissingKeys(), dispatcher);
        IncreaseCommand = new(_ => Controller.ChangeVolume(1));
        DecreaseCommand = new(_ => Controller.ChangeVolume(-1));
        MuteCommand = new(_ => Controller.ToggleMute());
        AddGroupCommand = new(_ => AddGroup());
        RemoveGroupCommand = new(_ => RemoveGroup(), _ => Groups.Count > 1);
        AddApplicationCommand = new(_ => ApplicationFileRequested?.Invoke());
        AssignMuteCommand = new(_ => ShortcutRequested?.Invoke(false, null));
        AssignDuckCommand = new(_ => ShortcutRequested?.Invoke(true, null));
        AssignApplicationCommand = new(app => ShortcutRequested?.Invoke(false, app as ApplicationItem));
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
        RestoreCommand = new(_ => Controller.RestoreAll());
        OpenSettingsFolderCommand = new(_ => { Directory.CreateDirectory(store.DirectoryPath); Open(store.DirectoryPath); });
        OpenRepositoryCommand = new(_ => Open("https://github.com/Sva1pone/KnobMixer"));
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
        foreach (var property in new[] { nameof(Enabled), nameof(EnabledLabel), nameof(ShowOverlay), nameof(StartWithWindows), nameof(ThemeIndex), nameof(ApplicationShortcuts) }) Raise(property);
        UpdateSummary();
    }

    private void UpdateGroup(Func<VolumeGroup, VolumeGroup> update)
    {
        Change(settings with { Groups = Groups.Select(g => g.Id == ActiveGroupId ? update(g) : g).ToList() });
        RaiseGroupProperties();
    }

    private void RaiseGroupProperties()
    {
        foreach (var property in new[] { nameof(ActiveGroupId), nameof(GroupName), nameof(StepPercent), nameof(PolicyIndex), nameof(PolicyExample),
            nameof(DuckPercent), nameof(ExcludeSelected), nameof(SelectionLabel), nameof(MuteShortcutLabel), nameof(DuckShortcutLabel), nameof(GroupMuted), nameof(MuteButtonText) }) Raise(property);
    }

    private void UpdateState(ControllerState state)
    {
        if (disposed) return;
        lastState = state;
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
        Raise(nameof(GroupMuted)); Raise(nameof(MuteButtonText));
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
        var selected = Applications.Where(a => settings.ActiveGroup.Includes(a.Key)).ToArray();
        var sessions = lastState?.Sessions.Where(s => settings.ActiveGroup.Includes(s.ApplicationKey)).ToArray() ?? [];
        GroupVolume = sessions.Length == 0 ? "—" : sessions.All(s => s.Muted) ? "Mute" : $"{Math.Round(sessions.Min(s => s.Volume) * 100)}%";
        SelectionSummary = selected.Length == 0 ? "Приложения не выбраны" : string.Join(", ", selected.Select(a => a.Name));
    }

    private void HandleInput(ControlInput input)
    {
        switch (input.Kind)
        {
            case ControlInputKind.VolumeUp: LastInput = "Крутилка: громче"; Controller.ChangeVolume(1); break;
            case ControlInputKind.VolumeDown: LastInput = "Крутилка: тише"; Controller.ChangeVolume(-1); break;
            case ControlInputKind.ToggleMute: LastInput = "Крутилка: mute"; Controller.ToggleMute(); break;
            case ControlInputKind.GroupMute: Controller.ToggleMute(input.GroupId); break;
            case ControlInputKind.ApplicationMute:
                if (input.Application is { } muted) Controller.ToggleApplicationMute(muted.ApplicationKey, muted.ApplicationName); break;
            case ControlInputKind.DuckStart:
                Controller.BeginDuck(input.Token!, input.GroupId, input.Application?.ApplicationKey, input.Application?.ApplicationName,
                    input.Application?.DuckPercent ?? 20); break;
            case ControlInputKind.DuckEnd: Controller.EndDuck(input.Token!); break;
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
        if (!shortcut.IsSafe) return "Добавьте Ctrl, Alt или Win, чтобы сочетание не мешало печатать.";
        var existingApp = app is null ? null : settings.ApplicationShortcuts.FirstOrDefault(s => s.ApplicationKey == app.Key
            && s.Action == (duck ? ShortcutAction.HoldToDuck : ShortcutAction.ToggleMute));
        var conflict = shortcut.IsAssigned && (Groups.Any(g =>
                (app is not null || g.Id != ActiveGroupId || duck) && g.MuteShortcut == shortcut
                || (app is not null || g.Id != ActiveGroupId || !duck) && g.DuckShortcut == shortcut)
            || settings.ApplicationShortcuts.Any(s => s.Id != existingApp?.Id && s.Shortcut == shortcut));
        if (conflict) return "Это сочетание уже назначено. Выберите другое или удалите прежнее назначение.";
        if (app is null) UpdateGroup(g => duck ? g with { DuckShortcut = shortcut } : g with { MuteShortcut = shortcut });
        else
        {
            var binding = new ApplicationShortcut { Id = existingApp?.Id ?? Guid.NewGuid().ToString("N"), ApplicationKey = app.Key,
                ApplicationName = app.Name, Shortcut = shortcut, Action = duck ? ShortcutAction.HoldToDuck : ShortcutAction.ToggleMute };
            Change(settings with { ApplicationShortcuts = settings.ApplicationShortcuts.Where(s => s.Id != binding.Id)
                .Concat(shortcut.IsAssigned ? [binding] : []).ToList() });
        }
        return null;
    }

    public void CompleteSetup()
    {
        Keyboard.Learning = false;
        Change(settings with { SetupCompleted = true, Enabled = true });
        if (!IsReview) SettingsStore.SetStartup(StartWithWindows, Environment.ProcessPath!);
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
        Keyboard.Dispose(); Controller.Dispose(); keyTimer.Stop(); Save();
    }
}

public sealed record ShortcutListItem(ApplicationShortcut Binding, string Name, string Action, string Keys);
