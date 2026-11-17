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
            ["PageBrush"] = "#0D1419", ["SurfaceBrush"] = "#151F26", ["SoftBrush"] = "#1D2C34", ["LineBrush"] = "#30414C",
            ["TextBrush"] = "#EEF5F7", ["MutedBrush"] = "#A7BAC4", ["AccentBrush"] = "#52D6B1", ["AccentTextBrush"] = "#082C24"
        } : new Dictionary<string, string>
        {
            ["PageBrush"] = "#F5F7FA", ["SurfaceBrush"] = "#FFFFFF", ["SoftBrush"] = "#EAF1F2", ["LineBrush"] = "#DFE6EB",
            ["TextBrush"] = "#17282E", ["MutedBrush"] = "#5A6B75", ["AccentBrush"] = "#087F77", ["AccentTextBrush"] = "#FFFFFF"
        };
        foreach (var pair in colors) resources[pair.Key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(pair.Value));
        if (SystemParameters.HighContrast)
        {
            resources["PageBrush"] = resources["SurfaceBrush"] = resources["SoftBrush"] = SystemColors.WindowBrush;
            resources["TextBrush"] = resources["MutedBrush"] = resources["LineBrush"] = SystemColors.WindowTextBrush;
            resources["AccentBrush"] = SystemColors.HighlightBrush;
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
