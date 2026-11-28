using System.Runtime.InteropServices;
using global::Windows.ApplicationModel;
using global::Windows.ApplicationModel.Activation;

namespace KnobMixer.Windows;

public static class PackageStartup
{
    private const string TaskId = "KnobMixerStartup";
    private const int InsufficientBuffer = 122;
    public static bool HasIdentity
    {
        get
        {
            uint length = 0;
            return GetCurrentPackageFullName(ref length, IntPtr.Zero) == InsufficientBuffer;
        }
    }

    public static bool IsStartupActivation()
    {
        if (!HasIdentity) return false;
        try { return AppInstance.GetActivatedEventArgs()?.Kind == ActivationKind.StartupTask; }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { return false; }
    }

    public static Task<bool> GetEnabledAsync() => Task.Run(async () =>
    {
        try
        {
            var task = await StartupTask.GetAsync(TaskId);
            return IsEnabled(task.State);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { return false; }
    });

    public static Task<bool> SetEnabledAsync(bool enabled) => Task.Run(async () =>
    {
        var task = await StartupTask.GetAsync(TaskId);
        if (enabled)
            return IsEnabled(task.State) || IsEnabled(await task.RequestEnableAsync());
        task.Disable();
        return IsEnabled(task.State);
    });

    private static bool IsEnabled(StartupTaskState state)
        => state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, IntPtr packageFullName);
}
