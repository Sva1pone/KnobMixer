using Microsoft.Win32;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using static KnobMixer.Services.OverlayPalette;

namespace KnobMixer.Services;

public static class ThemeService
{
    public static bool IsDark { get; private set; }
    public static bool SystemIsDark => IsSystemDark();
    private static bool? appliedDark;
    private static Color captionColor;

    public static void Apply(AppTheme theme, OverlayAccent accent = OverlayAccent.Lavender)
    {
        var dark = theme == AppTheme.Dark || theme == AppTheme.System && IsSystemDark();
        IsDark = dark;
        var resources = Application.Current.Resources;
        if (appliedDark != dark)
        {
            resources.MergedDictionaries[0] = new ResourceDictionary
            {
                Source = new Uri($"/PresentationFramework.Fluent;component/Themes/Fluent.{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative)
            };
            appliedDark = dark;
        }
        var darkPalette = From(new() { Theme = OverlayTheme.Dark, Accent = accent });
        var lightPalette = From(new() { Theme = OverlayTheme.Light, Accent = accent });
        var palette = dark ? darkPalette : lightPalette;
        var tone = palette.Middle;
        var ink = palette.Accent;
        var canvas = dark ? Color.FromRgb(31, 32, 39) : Colors.White;
        var buttonFill = dark ? darkPalette.Accent : lightPalette.Accent;
        var buttonText = dark ? Color.FromRgb(25, 24, 32) : Colors.White;
        var page = Blend(canvas, tone, dark ? .57 : .46);
        var surface = Blend(canvas, tone, dark ? .80 : .24);
        captionColor = Blend(canvas, tone, dark ? .8 : .64);
        var colors = new Dictionary<string, Color>
        {
            ["PageBrush"] = page, ["SurfaceBrush"] = surface, ["SoftBrush"] = Blend(surface, ink, dark ? .15 : .09),
            ["LineBrush"] = Blend(surface, ink, dark ? .24 : .18), ["TextBrush"] = palette.Text,
            ["MutedBrush"] = palette.Secondary, ["AccentBrush"] = ink, ["AccentTextBrush"] = buttonText,
            ["StepTextBrush"] = buttonText
        };
        foreach (var pair in colors) resources[pair.Key] = new SolidColorBrush(pair.Value);
        resources["WindowBackdropBrush"] = Gradient(page, Blend(page, tone, .28), 50);
        resources["SidebarBrush"] = Gradient(Blend(page, tone, .48), Blend(page, tone, .24), 90);
        resources["BindingSurfaceBrush"] = Gradient(Blend(surface, ink, .09), Blend(surface, ink, .04), 90);
        resources["ChromeBrush"] = Gradient(captionColor, Blend(captionColor, tone, .22), 0);
        resources["StepBrush"] = Gradient(buttonFill, Blend(buttonFill, tone, .09), 90);
        resources["NavSelectedBrush"] = Gradient(Blend(surface, ink, .24), Blend(surface, ink, .15), 90);
        resources["PrimaryBrush"] = Gradient(buttonFill, Blend(buttonFill, dark ? tone : buttonText, dark ? .12 : .05), 90);
        resources["ButtonRimBrush"] = Gradient(Blend(buttonFill, Colors.White, .28), Blend(buttonFill, Colors.Black, .15), 90);
        resources["SystemAccentColor"] = buttonFill;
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
            resources["ButtonRimBrush"] = SystemColors.HighlightBrush;
            resources["SystemAccentColor"] = SystemColors.HighlightColor;
            captionColor = SystemColors.WindowColor;
        }
        foreach (Window window in Application.Current.Windows) ApplyCaption(window);
    }

    private static LinearGradientBrush Gradient(Color first, Color second, double angle) => new(first, second, angle);

    public static void ApplyCaption(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var dark = IsDark ? 1 : 0;
        DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        var caption = captionColor.R | (captionColor.G << 8) | (captionColor.B << 16);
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
