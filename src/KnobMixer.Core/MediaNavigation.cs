namespace KnobMixer.Core;

public sealed record MediaNavigationTarget(string Key, string Name)
{
    public const string WindowsPhotosKey = "Microsoft.Windows.Photos";

    public bool IsWindowsPhotos => Key.Equals(WindowsPhotosKey, StringComparison.OrdinalIgnoreCase)
        || Key.Equals("Microsoft.Photos.exe", StringComparison.OrdinalIgnoreCase)
        || Key.Equals("Photos.exe", StringComparison.OrdinalIgnoreCase);
}

public static class MediaNavigation
{
    public const int SecondsPerDetent = 5;

    public static int RotationDirection(Shortcut input, KnobBinding knob, ShortcutModifiers modifier)
    {
        if (Matches(input, knob.Increase, modifier)) return 1;
        return Matches(input, knob.Decrease, modifier) ? -1 : 0;
    }

    public static bool Matches(Shortcut input, Shortcut binding, ShortcutModifiers modifier)
        => modifier != ShortcutModifiers.None && (binding.Modifiers & modifier) == 0
            && input == (binding with { Modifiers = binding.Modifiers | modifier });

    public static TimeSpan SeekPosition(TimeSpan position, TimeSpan start, TimeSpan end, int detents)
        => TimeSpan.FromSeconds(Math.Clamp(position.TotalSeconds + (double)SecondsPerDetent * detents,
            start.TotalSeconds, end.TotalSeconds));
}
