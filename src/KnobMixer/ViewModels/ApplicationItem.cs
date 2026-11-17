using System.Windows.Media;

namespace KnobMixer.ViewModels;

public sealed class ApplicationItem(KnownApplication application, ImageSource? icon) : ObservableObject
{
    private bool selected;
    private string status = "Нет аудио · включите воспроизведение";
    private double volume;
    private bool muted;
    private bool available;
    public string Key => application.Key;
    public string Name => application.Name;
    public string? ExecutablePath => application.ExecutablePath;
    public string ProcessName => Path.GetFileName(application.ExecutablePath ?? application.Key);
    public ImageSource? Icon { get; } = icon;
    public bool HasIcon => Icon is not null;
    public bool IsSelected { get => selected; set { if (Set(ref selected, value)) SelectionChanged?.Invoke(this); } }
    public string Status { get => status; private set => Set(ref status, value); }
    public double Volume { get => volume; private set { if (Set(ref volume, value)) Raise(nameof(VolumeText)); } }
    public string VolumeText => available ? muted ? "Mute" : $"{Math.Round(volume)}%" : "—";
    public bool Available { get => available; private set => Set(ref available, value); }
    public bool Muted { get => muted; private set { if (Set(ref muted, value)) Raise(nameof(VolumeText)); } }
    public event Action<ApplicationItem>? SelectionChanged;

    public void Update(IReadOnlyList<SessionInfo> sessions)
    {
        Available = sessions.Count > 0;
        Volume = sessions.Count > 0 ? sessions.Min(s => s.Volume) * 100 : 0;
        Muted = sessions.Count > 0 && sessions.All(s => s.Muted);
        Status = sessions.Count == 0 ? "Нет аудио · включите воспроизведение"
            : Muted ? "Звук выключен" : sessions.Any(s => s.Playing) ? "Воспроизводится" : "На паузе";
        Raise(nameof(VolumeText));
    }
}
