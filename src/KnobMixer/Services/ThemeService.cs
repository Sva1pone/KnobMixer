using Microsoft.Win32;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace KnobMixer.Services;

public static class ThemeService
{
    public static bool IsDark { get; private set; }
    public static bool SystemIsDark => IsSystemDark();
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
        resources["WindowBackdropBrush"] = Gradient(dark ? "#34323D" : "#F9F7FC", dark ? "#3E3B47" : "#F4F1F8", 50);
        resources["SidebarBrush"] = Gradient(dark ? "#3D3A46" : "#F3F0F8", dark ? "#3C3945" : "#F7F4FB", 90);
        resources["BindingSurfaceBrush"] = Gradient(dark ? "#4C4856" : "#F2EEF8", dark ? "#45424E" : "#F5F2F9", 90);
        resources["ChromeBrush"] = Gradient(dark ? "#302E38" : "#EBE8F2", dark ? "#36343F" : "#F0EDF5", 0);
        resources["StepBrush"] = Gradient(dark ? "#8E80B3" : "#DCD0F2", dark ? "#A391C5" : "#C9B9E7", 90);
        resources["StepTextBrush"] = dark ? Brushes.White : new SolidColorBrush(Color.FromRgb(56, 44, 84));
        resources["NavSelectedBrush"] = Gradient(dark ? "#756285" : "#E4D9F5", dark ? "#655172" : "#EDE3F9", 90);
        resources["PrimaryBrush"] = Gradient(dark ? "#C4AEE0" : "#A68ACE", dark ? "#AD8EC7" : "#8A65B4", 90);
        resources["ButtonRimBrush"] = Gradient(dark ? "#D7C7E9" : "#C4ACDE", dark ? "#8A739F" : "#815AA9", 90);
        resources["AccentTextBrush"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? "#302339" : "#FFFFFF"));
        if (SystemParameters.HighContrast)
        {
            resources["PageBrush"] = resources["SurfaceBrush"] = resources["SoftBrush"] = SystemColors.WindowBrush;
            resources["TextBrush"] = resources["MutedBrush"] = resources["LineBrush"] = SystemColors.WindowTextBrush;
            resources["AccentBrush"] = SystemColors.HighlightBrush;
            resources["PrimaryBrush"] = SystemColors.HighlightBrush;
            resources["WindowBackdropBrush"] = resources["SidebarBrush"] = resources["BindingSurfaceBrush"] = SystemColors.WindowBrush;
            resources["ChromeBrush"] = SystemColors.WindowBrush;
            resources["StepBrush"] = SystemColors.HighlightBrush;
            resources["StepTextBrush"] = SystemColors.HighlightTextBrush;
            resources["NavSelectedBrush"] = SystemColors.HighlightBrush;
            resources["AccentTextBrush"] = SystemColors.HighlightTextBrush;
        }
        foreach (Window window in Application.Current.Windows) ApplyCaption(window);
    }

    private static LinearGradientBrush Gradient(string first, string second, double angle)
        => new((Color)ColorConverter.ConvertFromString(first), (Color)ColorConverter.ConvertFromString(second), angle);

    public static void ApplyCaption(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var dark = IsDark ? 1 : 0;
        DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        var caption = IsDark ? 0x373132 : 0xF5F3F4;
        DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
        var corners = 2; DwmSetWindowAttribute(handle, 33, ref corners, sizeof(int));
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
