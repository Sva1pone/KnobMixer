namespace KnobMixer.Core;

public interface IAudioSession
{
    string Id { get; }
    string ApplicationKey { get; }
    string ApplicationName { get; }
    double Volume { get; set; }
    bool Muted { get; set; }
}

public sealed record SessionInfo(string Id, string ApplicationKey, string ApplicationName, string? ExecutablePath,
    double Volume, bool Muted, bool Playing, string DeviceId);

public sealed record EffectRequest(string Token, VolumeGroup Group, bool Mute = false, double Multiplier = 1);
public sealed record OperationResult(bool Changed, string Message, double? Volume = null, bool Muted = false,
    IReadOnlyList<string>? ApplicationNames = null);

public static class VolumePlanner
{
    public static double[]? Plan(IReadOnlyList<double> volumes, int direction, int stepPercent, VolumePolicy policy)
    {
        if (volumes.Count == 0) return [];
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (stepPercent is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(stepPercent));
        if (volumes.Any(v => !double.IsFinite(v) || v is < 0 or > 1)) throw new ArgumentOutOfRangeException(nameof(volumes));
        var minimum = volumes.Min();
        if (policy == VolumePolicy.RequireEqual && volumes.Max() - minimum > 0.001) return null;
        var step = direction * stepPercent / 100.0;
        return volumes.Select(v => Math.Clamp((policy == VolumePolicy.AlignToQuietest ? minimum : v) + step, 0, 1)).ToArray();
    }
}
