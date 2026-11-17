using System.Diagnostics;
using System.Runtime.InteropServices;
using KnobMixer.Core;

namespace KnobMixer.Windows;

public sealed class AudioSession : IAudioSession, IDisposable
{
    private object? control;
    private readonly ISimpleAudioVolume volume;
    private static readonly Guid Context = new("D815803C-273F-4448-8FD9-894E008A9DB6");
    public string Id { get; }
    public string ApplicationKey { get; }
    public string ApplicationName { get; }
    public string ExecutablePath { get; }
    public string DeviceId { get; }
    public bool Playing { get; }

    internal AudioSession(object control, string id, string name, string path, string deviceId, bool playing)
    {
        this.control = control;
        volume = (ISimpleAudioVolume)control;
        Id = id;
        ApplicationName = name;
        ExecutablePath = path;
        ApplicationKey = Path.GetFileName(path).ToUpperInvariant();
        DeviceId = deviceId;
        Playing = playing;
    }

    public double Volume
    {
        get { volume.GetMasterVolume(out var value); return value; }
        set { var context = Context; volume.SetMasterVolume((float)Math.Clamp(value, 0, 1), ref context); }
    }
    public bool Muted
    {
        get { volume.GetMute(out var value); return value; }
        set { var context = Context; volume.SetMute(value, ref context); }
    }

    public SessionInfo Snapshot() => new(Id, ApplicationKey, ApplicationName, ExecutablePath, Volume, Muted, Playing, DeviceId);
    public void Dispose() { CoreAudioBackend.Release(control); control = null; }
}

public sealed class SessionBatch(List<AudioSession> sessions) : IDisposable
{
    public IReadOnlyList<AudioSession> Sessions { get; } = sessions;
    public void Dispose() { foreach (var session in Sessions) session.Dispose(); }
}

public sealed record EndpointInfo(string Id, double Volume, bool Muted);

public sealed class CoreAudioBackend
{
    private static readonly Guid ManagerId = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
    private static readonly Guid EndpointVolumeId = new("5CDF2C82-841E-4546-9722-0CF74078229A");
    private readonly Dictionary<string, string> displayNames = new(StringComparer.OrdinalIgnoreCase);

    internal static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }

    public SessionBatch OpenSessions()
    {
        List<AudioSession> result = [];
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? devices = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            enumerator.EnumAudioEndpoints(0, 1, out devices);
            devices.GetCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                IMMDevice? device = null;
                object? manager = null;
                IAudioSessionEnumerator? sessions = null;
                try
                {
                    devices.Item(i, out device);
                    device.GetId(out var deviceId);
                    var iid = ManagerId;
                    device.Activate(ref iid, 23, IntPtr.Zero, out manager);
                    ((IAudioSessionManager2)manager).GetSessionEnumerator(out sessions);
                    sessions.GetCount(out var sessionCount);
                    for (var j = 0; j < sessionCount; j++)
                    {
                        object? control = null;
                        try
                        {
                            sessions.GetSession(j, out control);
                            var info = (IAudioSessionControl2)control;
                            info.GetState(out var state);
                            if (state == 2) continue;
                            info.GetProcessId(out var pid);
                            if (pid == 0) continue;
                            using var process = Process.GetProcessById((int)pid);
                            var path = process.MainModule?.FileName;
                            if (string.IsNullOrEmpty(path)) continue;
                            info.GetSessionInstanceIdentifier(out var id);
                            var name = GetDisplayName(path);
                            result.Add(new(control, id, name, path, deviceId, state == 1));
                            control = null;
                        }
                        catch (Exception ex) when (ex is COMException or ArgumentException or System.ComponentModel.Win32Exception or InvalidOperationException) { }
                        finally { Release(control); }
                    }
                }
                catch (COMException) { }
                finally { Release(sessions); Release(manager); Release(device); }
            }
            return new(result);
        }
        catch
        {
            foreach (var session in result) session.Dispose();
            throw;
        }
        finally { Release(devices); Release(enumerator); }
    }

    private string GetDisplayName(string path)
    {
        if (displayNames.TryGetValue(path, out var name)) return name;
        try { name = FileVersionInfo.GetVersionInfo(path).FileDescription; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
        name = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(path) : name;
        displayNames[path] = name;
        return name;
    }

    public IReadOnlyList<EndpointInfo> ReadEndpoints()
    {
        List<EndpointInfo> result = [];
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? devices = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            enumerator.EnumAudioEndpoints(0, 1, out devices);
            devices.GetCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                IMMDevice? device = null;
                object? control = null;
                try
                {
                    devices.Item(i, out device);
                    device.GetId(out var id);
                    var iid = EndpointVolumeId;
                    device.Activate(ref iid, 23, IntPtr.Zero, out control);
                    var volume = (IAudioEndpointVolume)control;
                    volume.GetMasterVolumeLevelScalar(out var level);
                    volume.GetMute(out var muted);
                    result.Add(new(id, level, muted));
                }
                finally { Release(control); Release(device); }
            }
            return result;
        }
        finally { Release(devices); Release(enumerator); }
    }
}
