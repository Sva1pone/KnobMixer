using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Threading;
using Microsoft.Win32;

namespace KnobMixer;

public partial class App
{
    private static readonly HttpClient UpdateHttp = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly GitHubUpdates updater = new(UpdateHttp);
    private readonly CancellationTokenSource updatesCancellation = new();
    private DispatcherTimer? updateTimer;
    private Version? notifiedVersion;

    private void StartUpdates()
    {
        model!.UpdatesAvailable = true;
        model.UpdateStatus = $"Установлена версия {CurrentVersion.ToString(3)}";
        model.CheckUpdatesRequested += () => _ = CheckUpdatesAsync(manual: true);
        model.InstallUpdateRequested += () => _ = InstallUpdateAsync();
        tray!.BalloonTipClicked += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            model.Page = 3;
            ShowMain();
        });
        updateTimer = new() { Interval = TimeSpan.FromSeconds(30) };
        updateTimer.Tick += (_, _) =>
        {
            updateTimer.Interval = TimeSpan.FromDays(1);
            if (model.CheckForUpdatesAutomatically) _ = CheckUpdatesAsync(manual: false);
        };
        updateTimer.Start();
    }

    private void StopUpdates()
    {
        updateTimer?.Stop();
        updatesCancellation.Cancel();
    }

    private static Version CurrentVersion => typeof(App).Assembly.GetName().Version!;

    private static bool IsPortable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\KnobMixer_is1");
        return key?.GetValue("Inno Setup: App Path") is not string installPath
            || !string.Equals(Path.Combine(installPath, "KnobMixer.exe"), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
    }

    private async Task CheckUpdatesAsync(bool manual)
    {
        if (model is null || model.UpdateBusy || exiting) return;
        model.UpdateBusy = true;
        var previousStatus = model.UpdateStatus;
        if (manual) model.UpdateStatus = "Проверяем релизы GitHub…";
        try
        {
            model.AvailableUpdate = await updater.CheckAsync(CurrentVersion, IsPortable(), updatesCancellation.Token);
            if (exiting) return;
            var update = model.AvailableUpdate;
            model.UpdateStatus = update is null ? $"Версия {CurrentVersion.ToString(3)} актуальна" : $"Доступна версия {update.Version.ToString(3)}";
            if (update is not null && !manual && notifiedVersion != update.Version)
            {
                notifiedVersion = update.Version;
                tray?.ShowBalloonTip(5000, "Доступно обновление KnobMixer", $"Версия {update.Version.ToString(3)}. Нажмите, чтобы открыть обновления.",
                    System.Windows.Forms.ToolTipIcon.Info);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or InvalidDataException
            or OperationCanceledException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            if (!exiting) model.UpdateStatus = manual ? "Не удалось проверить релизы GitHub. Повторите попытку позже." : previousStatus;
        }
        finally { model.UpdateBusy = false; }
    }

    private async Task InstallUpdateAsync()
    {
        if (model?.AvailableUpdate is not { } update || model.UpdateBusy || exiting) return;
        model.UpdateBusy = true;
        model.UpdateStatus = $"Загружаем версию {update.Version.ToString(3)}…";
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KnobMixer", "updates");
            using var download = CancellationTokenSource.CreateLinkedTokenSource(updatesCancellation.Token);
            download.CancelAfter(TimeSpan.FromMinutes(5));
            var path = await updater.DownloadAsync(update, folder, download.Token);
            if (exiting) return;
            var start = new ProcessStartInfo(path) { UseShellExecute = true };
            if (update.Portable)
            {
                start.ArgumentList.Add("--apply-portable-update");
                start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                start.ArgumentList.Add(Environment.ProcessPath!);
            }
            else
            {
                start.ArgumentList.Add("/FROMAPPUPDATE");
                start.ArgumentList.Add("/SILENT");
                start.ArgumentList.Add("/NORESTART");
            }
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Update process did not start.");
            Quit();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or Win32Exception
            or UnauthorizedAccessException or InvalidOperationException)
        {
            if (!exiting) model.UpdateStatus = "Не удалось установить обновление. Повторите загрузку.";
        }
        finally { model.UpdateBusy = false; }
    }

    private static bool ApplyPortableUpdate(string[] args)
    {
        if (args.Length != 3 || !int.TryParse(args[1], out var processId) || processId <= 0
            || processId == Environment.ProcessId || !Path.IsPathFullyQualified(args[2])) return false;
        var target = Path.GetFullPath(args[2]);
        var source = Environment.ProcessPath!;
        if (string.Equals(target, source, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase)) return false;
        var staged = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var backup = staged + ".bak";
        try
        {
            try
            {
                using var previous = Process.GetProcessById(processId);
                if (!target.Equals(previous.MainModule?.FileName, StringComparison.OrdinalIgnoreCase) || !previous.WaitForExit(15000))
                    throw new InvalidOperationException("The previous KnobMixer process did not exit.");
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException && !IsProcessRunning(processId)) { }

            var version = FileVersionInfo.GetVersionInfo(target);
            if (version.ProductName != "KnobMixer" || !Version.TryParse(version.FileVersion, out var previousVersion)
                || previousVersion >= CurrentVersion) throw new InvalidDataException("The target is not an older version of KnobMixer.");

            File.Copy(source, staged);
            File.Replace(staged, target, backup);
            try
            {
                using var restarted = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })
                    ?? throw new InvalidOperationException("Updated KnobMixer did not start.");
            }
            catch
            {
                File.Replace(backup, target, null);
                using var restarted = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                throw;
            }
            TryDeleteUpdateFile(backup);
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or Win32Exception or UnauthorizedAccessException or InvalidOperationException)
        {
            Log(ex);
            MessageBox.Show("Не удалось заменить переносную версию. Откройте KnobMixer и повторите попытку.", "KnobMixer",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        finally { TryDeleteUpdateFile(staged); }
    }

    private static bool IsProcessRunning(int id)
    {
        try { using var process = Process.GetProcessById(id); return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }

    private static void TryDeleteUpdateFile(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
