using System.Runtime.InteropServices;
using KnobMixer.Core;

namespace KnobMixer.Windows;

public enum ControlInputKind { VolumeUp, VolumeDown, ToggleMute, GroupMute, ApplicationMute, DuckStart, DuckEnd, Learned, Captured,
    NextTrack, PreviousTrack, TogglePlayback, PausePlayback, CycleForward, CycleBackward, CommitApplication,
    NavigateMedia, SwitchMedia, ToggleSelectedPlayback }
public sealed record ControlInput(ControlInputKind Kind, int VirtualKey = 0, string? GroupId = null,
    ApplicationShortcut? Application = null, Shortcut? Shortcut = null, string? Token = null, int Direction = 0);

public sealed class KeyboardRouter : IDisposable
{
    private delegate IntPtr HookCallback(int code, IntPtr message, IntPtr data);
    private readonly HookCallback callback;
    private readonly Action<Action> dispatch;
    private readonly Dictionary<int, List<ControlInput>> held = [];
    private readonly HashSet<int> swallowed = [];
    private readonly Dictionary<int, DateTime> releasedCandidates = [];
    private MixerSettings settings;
    private IntPtr hook;
    private bool cycling;
    private DateTime? cycleReleaseSince;
    private readonly bool injectedOnly;
    private ShortcutModifiers injectedModifiers;
    public bool Learning { get; set; }
    public bool CapturingShortcut { get; set; }
    public event Action<ControlInput>? InputReceived;

    public KeyboardRouter(MixerSettings settings, Action<Action> dispatch, bool injectedOnly = false)
    {
        this.settings = settings; this.injectedOnly = injectedOnly;
        this.dispatch = dispatch;
        callback = OnKeyboard;
        hook = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    public void UpdateSettings(MixerSettings value)
    {
        if (!value.Enabled) ReleaseHeld();
        settings = value;
    }

    private void Emit(ControlInput input) => dispatch(() => InputReceived?.Invoke(input));

    private IntPtr OnKeyboard(int code, IntPtr message, IntPtr data)
    {
        if (code < 0) return CallNextHookEx(hook, code, message, data);
        if (injectedOnly && (Marshal.ReadInt32(data, 8) & 0x10) == 0) return CallNextHookEx(hook, code, message, data);
        var key = Marshal.ReadInt32(data);
        var type = message.ToInt32();
        var down = type is 0x100 or 0x104;
        var up = type is 0x101 or 0x105;
        if (!down && !up) return CallNextHookEx(hook, code, message, data);
        if (injectedOnly && IsModifier(key))
        {
            if (down) injectedModifiers |= ModifierForKey(key);
            else injectedModifiers &= ~ModifierForKey(key);
        }
        if (up && IsModifier(key))
        {
            var released = ModifierForKey(key);
            if (cycling && released == settings.CycleModifier) CommitCycle();
            foreach (var pair in held.ToArray())
            {
                if (!pair.Value.Any(a => a.Shortcut?.Modifiers.HasFlag(released) == true)) continue;
                foreach (var action in pair.Value) Emit(action with { Kind = ControlInputKind.DuckEnd });
                held.Remove(pair.Key);
            }
        }
        if (up && swallowed.Remove(key))
        {
            if (held.Remove(key, out var actions))
                foreach (var action in actions) Emit(action with { Kind = ControlInputKind.DuckEnd });
            releasedCandidates.Remove(key);
            return new(1);
        }
        var shortcut = new Shortcut(key, CurrentModifiers());
        if (CapturingShortcut && !IsModifier(key) && down)
        {
            if (!swallowed.Contains(key)) Emit(new(ControlInputKind.Captured, key, Shortcut: shortcut));
            swallowed.Add(key);
            return new(1);
        }
        if (Learning && !IsModifier(key) && key != 0x1B && !(key == 0x73 && shortcut.Modifiers == ShortcutModifiers.Alt))
        {
            if (down && swallowed.Add(key)) Emit(new(ControlInputKind.Learned, key, Shortcut: shortcut));
            return new(1);
        }
        if (settings.YandexMediaKeys && key is >= 0xB0 and <= 0xB3)
        {
            if (down && swallowed.Add(key)) Emit(new(key switch
            {
                0xB0 => ControlInputKind.NextTrack,
                0xB1 => ControlInputKind.PreviousTrack,
                0xB2 => ControlInputKind.PausePlayback,
                _ => ControlInputKind.TogglePlayback
            }, key));
            return new(1);
        }
        if (!settings.Enabled) return CallNextHookEx(hook, code, message, data);
        if (down)
        {
            var actions = Match(shortcut);
            if (actions.Count > 0)
            {
                if (swallowed.Add(key))
                {
                    held[key] = actions.Where(a => a.Kind == ControlInputKind.DuckStart).ToList();
                    foreach (var action in actions) Emit(action);
                }
                return new(1);
            }
            if (settings.MediaSwitchingEnabled)
            {
                var direction = MediaNavigation.RotationDirection(shortcut, settings.Knob, settings.MediaSwitchingModifier);
                if (direction != 0)
                {
                    swallowed.Add(key);
                    Emit(new(ControlInputKind.SwitchMedia, key, Direction: direction));
                    return new(1);
                }
                if (MediaNavigation.Matches(shortcut, settings.Knob.Mute, settings.MediaSwitchingModifier))
                {
                    if (swallowed.Add(key)) Emit(new(ControlInputKind.ToggleSelectedPlayback, key));
                    return new(1);
                }
            }
            var navigationDirection = settings.MediaNavigationEnabled
                ? MediaNavigation.RotationDirection(shortcut, settings.Knob, settings.MediaNavigationModifier) : 0;
            if (navigationDirection != 0)
            {
                swallowed.Add(key);
                Emit(new(ControlInputKind.NavigateMedia, key, Direction: navigationDirection));
                return new(1);
            }
            if (settings.ApplicationCycling && (ApplicationCycler.Matches(shortcut, settings.Knob.Increase, settings.CycleModifier)
                || ApplicationCycler.Matches(shortcut, settings.Knob.Decrease, settings.CycleModifier)))
            {
                cycling = true; cycleReleaseSince = null; swallowed.Add(key);
                Emit(new(key == settings.Knob.Increase.VirtualKey ? ControlInputKind.CycleForward : ControlInputKind.CycleBackward, key));
                return new(1);
            }
            var increase = MatchesKnob(shortcut, settings.Knob.Increase);
            var decrease = MatchesKnob(shortcut, settings.Knob.Decrease);
            var rotation = increase || decrease;
            if (swallowed.Contains(key) && !rotation) return new(1);
            if (rotation || MatchesKnob(shortcut, settings.Knob.Mute))
            {
                var firstDown = swallowed.Add(key);
                if (rotation || firstDown)
                    Emit(new(increase ? ControlInputKind.VolumeUp : decrease ? ControlInputKind.VolumeDown : PressInput(settings.PressAction), key));
                return new(1);
            }
        }
        return injectedOnly && IsModifier(key) ? new(1) : CallNextHookEx(hook, code, message, data);
    }

    public static ControlInputKind PressInput(KnobPressAction action) => action == KnobPressAction.TogglePlayback
        ? ControlInputKind.TogglePlayback : ControlInputKind.ToggleMute;

    private List<ControlInput> Match(Shortcut shortcut)
    {
        List<ControlInput> result = [];
        foreach (var group in settings.Groups)
        {
            if (group.MuteShortcut.IsAssigned && group.MuteShortcut == shortcut)
                result.Add(new(ControlInputKind.GroupMute, shortcut.VirtualKey, group.Id));
            if (group.DuckShortcut.IsAssigned && group.DuckShortcut == shortcut)
                result.Add(new(ControlInputKind.DuckStart, shortcut.VirtualKey, group.Id, Shortcut: shortcut, Token: "group:" + group.Id));
        }
        foreach (var app in settings.ApplicationShortcuts)
        {
            if (!app.Shortcut.IsAssigned || app.Shortcut != shortcut) continue;
            result.Add(new(app.Action == ShortcutAction.ToggleMute ? ControlInputKind.ApplicationMute : ControlInputKind.DuckStart,
                shortcut.VirtualKey, Application: app, Shortcut: shortcut, Token: "app:" + app.Id));
        }
        return result;
    }

    public void ReleaseMissingKeys()
    {
        if (cycling)
        {
            if ((CurrentModifiers() & settings.CycleModifier) != 0) cycleReleaseSince = null;
            else if (cycleReleaseSince is null) cycleReleaseSince = DateTime.UtcNow;
            else if (DateTime.UtcNow - cycleReleaseSince > TimeSpan.FromMilliseconds(600)) CommitCycle();
        }
        foreach (var pair in held.ToArray())
        {
            if ((GetAsyncKeyState(pair.Key) & 0x8000) != 0) { releasedCandidates.Remove(pair.Key); continue; }
            if (!releasedCandidates.TryGetValue(pair.Key, out var since)) { releasedCandidates[pair.Key] = DateTime.UtcNow; continue; }
            if (DateTime.UtcNow - since < TimeSpan.FromMilliseconds(600)) continue;
            foreach (var action in pair.Value) Emit(action with { Kind = ControlInputKind.DuckEnd });
            held.Remove(pair.Key);
            swallowed.Remove(pair.Key);
            releasedCandidates.Remove(pair.Key);
        }
    }

    public void ReleaseHeld()
    {
        if (cycling) CommitCycle();
        foreach (var action in held.Values.SelectMany(a => a)) Emit(action with { Kind = ControlInputKind.DuckEnd });
        held.Clear();
        releasedCandidates.Clear();
    }

    private void CommitCycle()
    {
        cycling = false; cycleReleaseSince = null; Emit(new(ControlInputKind.CommitApplication));
    }

    private static bool IsModifier(int key) => key is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or >= 0xA0 and <= 0xA5;
    private static bool MatchesKnob(Shortcut input, Shortcut binding) => input == binding
        || binding.Modifiers == ShortcutModifiers.None && input.VirtualKey is >= 0xAD and <= 0xAF && input.VirtualKey == binding.VirtualKey;
    private static ShortcutModifiers ModifierForKey(int key) => key switch
    {
        0x10 or 0xA0 or 0xA1 => ShortcutModifiers.Shift,
        0x11 or 0xA2 or 0xA3 => ShortcutModifiers.Control,
        0x12 or 0xA4 or 0xA5 => ShortcutModifiers.Alt,
        _ => ShortcutModifiers.Windows
    };
    private ShortcutModifiers CurrentModifiers()
    {
        if (injectedOnly) return injectedModifiers;
        var value = ShortcutModifiers.None;
        if ((GetAsyncKeyState(0x12) & 0x8000) != 0) value |= ShortcutModifiers.Alt;
        if ((GetAsyncKeyState(0x11) & 0x8000) != 0) value |= ShortcutModifiers.Control;
        if ((GetAsyncKeyState(0x10) & 0x8000) != 0) value |= ShortcutModifiers.Shift;
        if (((GetAsyncKeyState(0x5B) | GetAsyncKeyState(0x5C)) & 0x8000) != 0) value |= ShortcutModifiers.Windows;
        return value;
    }

    public void Dispose()
    {
        ReleaseHeld();
        if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        GC.KeepAlive(callback);
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookCallback callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)] private static extern IntPtr GetModuleHandle(string? name);
}
