using Microsoft.Win32;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace KnobMixer.Services;

public static class ThemeService
{
    public static bool IsDark { get; private set; }
    public static void Apply(AppTheme theme)
    {
        var dark = theme == AppTheme.Dark || theme == AppTheme.System && IsSystemDark();
        IsDark = dark;
        var resources = Application.Current.Resources;
        resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"/PresentationFramework.Fluent;component/Themes/Fluent.{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative)
        };
        var colors = dark ? new Dictionary<string, string>
        {
            ["PageBrush"] = "#323137", ["SurfaceBrush"] = "#3C3A42", ["SoftBrush"] = "#49434F", ["LineBrush"] = "#514D58",
            ["TextBrush"] = "#F1EDF5", ["MutedBrush"] = "#C0B9C6", ["AccentBrush"] = "#B9A6D3", ["AccentTextBrush"] = "#302736"
        } : new Dictionary<string, string>
        {
            ["PageBrush"] = "#F4F3F5", ["SurfaceBrush"] = "#FCFBFD", ["SoftBrush"] = "#ECE7F2", ["LineBrush"] = "#DEDAE3",
            ["TextBrush"] = "#29272E", ["MutedBrush"] = "#716B78", ["AccentBrush"] = "#8270AA", ["AccentTextBrush"] = "#FCFBFD"
        };
        foreach (var pair in colors) resources[pair.Key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pair.Value));
        resources["PrimaryBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? "#B9A6D3" : "#786393"));
        if (SystemParameters.HighContrast)
        {
            resources["PageBrush"] = resources["SurfaceBrush"] = resources["SoftBrush"] = SystemColors.WindowBrush;
            resources["TextBrush"] = resources["MutedBrush"] = resources["LineBrush"] = SystemColors.WindowTextBrush;
            resources["AccentBrush"] = SystemColors.HighlightBrush;
            resources["PrimaryBrush"] = SystemColors.HighlightBrush;
            resources["AccentTextBrush"] = SystemColors.HighlightTextBrush;
        }
        foreach (Window window in Application.Current.Windows) ApplyCaption(window);
    }

    public static void ApplyCaption(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var dark = IsDark ? 1 : 0;
        DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        var caption = IsDark ? 0x373132 : 0xF5F3F4;
        DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
    }

    private static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch (System.Security.SecurityException) { return false; }
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
