using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KnobMixer.Windows;

internal static class WindowsPhotosNavigation
{
    public static bool TryMove(int direction)
    {
        var window = GetForegroundWindow();
        var thread = GetWindowThreadProcessId(window, out _);
        if (thread == 0) return false;
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        if (!GetGUIThreadInfo(thread, ref info) || info.Active != window || info.Focus == IntPtr.Zero) return false;
        GetWindowThreadProcessId(info.Focus, out var processId);
        try
        {
            using var process = Process.GetProcessById((int)processId);
            var path = process.MainModule?.FileName ?? "";
            if (!path.Split(Path.DirectorySeparatorChar).Any(segment =>
                segment.StartsWith("Microsoft.Windows.Photos_", StringComparison.OrdinalIgnoreCase))) return false;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }

        if (window != GetForegroundWindow()) return false;
        const uint KeyDown = 0x0100, KeyUp = 0x0101;
        const uint Left = 0x25, Right = 0x27;
        const uint ExtendedScanCode = 4;
        var key = direction > 0 ? Right : Left;
        var scan = MapVirtualKey(key, ExtendedScanCode) & 0xFF;
        var press = (scan << 16) | (1u << 24) | 1;
        var release = press | (3u << 30);
        return PostMessage(info.Focus, KeyDown, key, new IntPtr(press))
            && PostMessage(info.Focus, KeyUp, key, new IntPtr(release));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size;
        public uint Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, nuint key, IntPtr data);
}
