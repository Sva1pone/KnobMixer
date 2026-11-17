namespace KnobMixer.Services;

public static class ShortcutText
{
    public static string Format(Shortcut shortcut)
    {
        if (!shortcut.IsAssigned) return "Назначить";
        List<string> parts = [];
        if (shortcut.Modifiers.HasFlag(ShortcutModifiers.Control)) parts.Add("Ctrl");
        if (shortcut.Modifiers.HasFlag(ShortcutModifiers.Alt)) parts.Add("Alt");
        if (shortcut.Modifiers.HasFlag(ShortcutModifiers.Shift)) parts.Add("Shift");
        if (shortcut.Modifiers.HasFlag(ShortcutModifiers.Windows)) parts.Add("Win");
        parts.Add(shortcut.VirtualKey switch
        {
            0xAD => "Mute", 0xAE => "Громкость −", 0xAF => "Громкость +", 0x20 => "Пробел",
            _ => KeyInterop.KeyFromVirtualKey(shortcut.VirtualKey).ToString()
        });
        return string.Join(" + ", parts);
    }
}
