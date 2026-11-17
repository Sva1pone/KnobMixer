using System.Diagnostics;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using KnobMixer.Core;
using KnobMixer.Windows;

namespace KnobMixer.Diagnostics;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--fixture") { PlaySilentFixture(); return 0; }
        if (args.FirstOrDefault() == "--hook-test") return HookTest(args[1]);
        var workerResult = 0;
        var worker = new Thread(() =>
        {
            try
            {
                object report = args.FirstOrDefault() == "--integration" ? VerifyAudio() : Snapshot();
                var json = JsonSerializer.Serialize(report, SettingsStore.JsonOptions);
                if (args.Length > 1) File.WriteAllText(args[1], json);
                else Console.WriteLine(json);
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); workerResult = 1; }
        });
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
        worker.Join();
        return workerResult;
    }

    private static object Snapshot()
    {
        var backend = new CoreAudioBackend();
        using var batch = backend.OpenSessions();
        return new { sessions = batch.Sessions.Select(s => s.Snapshot()).ToArray(), endpoints = backend.ReadEndpoints() };
    }

    private static void PlaySilentFixture()
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            const int samples = 22050;
            writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + samples * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
            writer.Write((short)1); writer.Write((short)1); writer.Write(samples);
            writer.Write(samples * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(samples * 2);
            writer.Write(new byte[samples * 2]);
        }
        stream.Position = 0;
        using var player = new SoundPlayer(stream);
        player.Load(); player.PlayLooping();
        Thread.Sleep(TimeSpan.FromMinutes(3));
    }

    private static object VerifyAudio()
    {
        var backend = new CoreAudioBackend();
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("No executable path");
        var fixtureKey = Path.GetFileName(executable).ToUpperInvariant();
        using var first = Process.Start(new ProcessStartInfo(executable, "--fixture") { CreateNoWindow = true, UseShellExecute = false })!;
        using var second = Process.Start(new ProcessStartInfo(executable, "--fixture") { CreateNoWindow = true, UseShellExecute = false })!;
        var checks = new List<string>();
        try
        {
            for (var attempt = 0; attempt < 40; attempt++)
            {
                using var pending = backend.OpenSessions();
                if (pending.Sessions.Count(s => s.ApplicationKey == fixtureKey) >= 2) break;
                Thread.Sleep(250);
            }
            using var batch = backend.OpenSessions();
            var targets = batch.Sessions.Where(s => s.ApplicationKey == fixtureKey).Take(2).ToArray();
            if (targets.Length != 2) throw new InvalidOperationException("Two audio fixtures could not start. This machine may have no audio endpoint.");
            var endpointsBefore = backend.ReadEndpoints();
            var othersBefore = batch.Sessions.Where(s => s.ApplicationKey != fixtureKey).Select(s => s.Snapshot()).ToArray();
            targets[0].Volume = .2; targets[1].Volume = .6;
            var engine = new VolumeEngine();
            var group = new VolumeGroup { Applications = [fixtureKey] };
            IReadOnlyList<IAudioSession> sessions = batch.Sessions;
            engine.ChangeVolume(sessions, group, 1);
            Check(targets.All(s => Math.Abs(s.Volume - .22) < .001), "Real audio: align to quietest", checks);
            targets[0].Volume = .2; targets[1].Volume = .6;
            engine.ChangeVolume(sessions, group with { Policy = VolumePolicy.KeepDifference }, 1);
            Check(Math.Abs(targets[0].Volume - .22) < .001 && Math.Abs(targets[1].Volume - .62) < .001,
                "Real audio: keep difference", checks);
            Check(!engine.ChangeVolume(sessions, group with { Policy = VolumePolicy.RequireEqual }, 1).Changed,
                "Real audio: strict group blocks mismatch", checks);
            targets[0].Muted = false; targets[1].Muted = true;
            engine.SetEffects(sessions, [new("mute", group, Mute: true)]);
            Check(targets.All(s => s.Muted), "Real audio: mute whole group", checks);
            engine.SetEffects(sessions, []);
            Check(!targets[0].Muted && targets[1].Muted, "Real audio: preserve originally muted member", checks);
            var originalLevels = targets.Select(s => s.Volume).ToArray();
            engine.SetEffects(sessions, [new("hold", group, Multiplier: .2)]);
            Check(targets.Select((s, i) => Math.Abs(s.Volume - originalLevels[i] * .2) < .001).All(b => b),
                "Real audio: hold-to-duck", checks);
            engine.SetEffects(sessions, []);
            Check(targets.Select((s, i) => Math.Abs(s.Volume - originalLevels[i]) < .001).All(b => b),
                "Real audio: release restores volume", checks);
            using (var feedback = new AutoResetEvent(false))
            using (var controller = new AudioController(new() { Groups = [group], ActiveGroupId = group.Id }))
            {
                var coordinator = new ControlCoordinator(controller);
                controller.FeedbackReady += _ => feedback.Set();
                void Send(ControlInput input)
                {
                    feedback.Reset();
                    if (!coordinator.Dispatch(input) || !feedback.WaitOne(5000)) throw new InvalidOperationException("Headless command did not complete");
                }
                Send(new(ControlInputKind.VolumeUp));
                Check(targets.All(s => Math.Abs(s.Volume - .24) < .001), "Headless command routing changes real group volume", checks);
                Send(new(ControlInputKind.ToggleMute));
                Check(targets.All(s => s.Muted), "Headless command routing mutes real group", checks);
                Send(new(ControlInputKind.ToggleMute));
                Check(!targets[0].Muted && targets[1].Muted, "Headless command routing restores prior mute states", checks);
                Send(new(ControlInputKind.DuckStart, GroupId: group.Id, Token: "fixture"));
                Check(targets.All(s => Math.Abs(s.Volume - .048) < .001), "Headless command routing ducks real group", checks);
                Send(new(ControlInputKind.DuckEnd, Token: "fixture"));
                Check(targets.All(s => Math.Abs(s.Volume - .24) < .001), "Headless command routing restores volume on release", checks);
                var appBinding = new ApplicationShortcut { ApplicationKey = fixtureKey, ApplicationName = "Fixture" };
                Send(new(ControlInputKind.ApplicationMute, Application: appBinding));
                Check(targets.All(s => s.Muted), "Headless app-specific mute targets the chosen application", checks);
                Send(new(ControlInputKind.ApplicationMute, Application: appBinding));
                Check(!targets[0].Muted && targets[1].Muted, "Headless app-specific mute restores prior states", checks);
            }
            var endpointsAfter = backend.ReadEndpoints();
            Check(JsonSerializer.Serialize(endpointsBefore) == JsonSerializer.Serialize(endpointsAfter),
                "System endpoint levels and mute remain unchanged", checks);
            var othersAfter = batch.Sessions.Where(s => s.ApplicationKey != fixtureKey).Select(s => s.Snapshot()).ToArray();
            Check(othersBefore.Length == othersAfter.Length && othersBefore.Zip(othersAfter)
                .All(p => p.First.Id == p.Second.Id && p.First.Volume == p.Second.Volume && p.First.Muted == p.Second.Muted),
                "Other applications remain unchanged", checks);
            return new { success = true, checks, fixtureSessions = targets.Length, endpoints = endpointsAfter.Count };
        }
        finally
        {
            if (!first.HasExited) first.Kill();
            if (!second.HasExited) second.Kill();
        }
    }

    private static void Check(bool value, string name, List<string> checks)
    {
        if (!value) throw new InvalidOperationException("FAIL: " + name);
        checks.Add(name);
    }

    private static int HookTest(string output)
    {
        using var context = new ApplicationContext();
        using var dispatcher = new Control();
        dispatcher.CreateControl();
        List<ControlInput> events = [];
        var group = new VolumeGroup { Id = "music", DuckShortcut = new(0x44, ShortcutModifiers.Control | ShortcutModifiers.Alt) };
        using var router = new KeyboardRouter(new MixerSettings { Groups = [group] }, a => dispatcher.BeginInvoke(a));
        router.InputReceived += events.Add;
        using var timer = new System.Windows.Forms.Timer { Interval = 350 };
        var step = 0;
        timer.Tick += (_, _) =>
        {
            switch (step++)
            {
                case 0: Press(0xAE); break;
                case 1: Press(0xAF); break;
                case 2: Press(0xAD); break;
                case 3: keybd_event(0x11, 0, 0, 0); keybd_event(0x12, 0, 0, 0); keybd_event(0x44, 0, 0, 0); break;
                case 4: keybd_event(0x11, 0, 2, 0); break;
                case 5: keybd_event(0x44, 0, 2, 0); keybd_event(0x12, 0, 2, 0); break;
                case 6: router.Learning = true; Press(0x7C); break;
                case 7:
                    router.Learning = false;
                    router.UpdateSettings(new() { Groups = [group], Knob = new() { Increase = new(0x7C), Decrease = new(0x7D), Mute = new(0x7E) } });
                    Press(0x7C); Press(0x7D); Press(0x7E); break;
                case 8:
                    router.CapturingShortcut = true;
                    keybd_event(0x11, 0, 0, 0); keybd_event(0x12, 0, 0, 0); Press(0x4B);
                    keybd_event(0x12, 0, 2, 0); keybd_event(0x11, 0, 2, 0); break;
                case 9:
                    router.CapturingShortcut = false;
                    var kinds = events.Select(e => e.Kind).ToArray();
                    var success = kinds.Contains(ControlInputKind.VolumeDown) && kinds.Contains(ControlInputKind.VolumeUp)
                        && kinds.Contains(ControlInputKind.ToggleMute) && kinds.Contains(ControlInputKind.DuckStart)
                        && kinds.Contains(ControlInputKind.DuckEnd) && events.Any(e => e.Kind == ControlInputKind.Learned && e.VirtualKey == 0x7C)
                        && events.Any(e => e.Kind == ControlInputKind.VolumeUp && e.VirtualKey == 0x7C)
                        && events.Any(e => e.Kind == ControlInputKind.Captured && e.Shortcut == new KnobMixer.Core.Shortcut(0x4B, ShortcutModifiers.Control | ShortcutModifiers.Alt));
                    File.WriteAllText(output, JsonSerializer.Serialize(new { success, events }, SettingsStore.JsonOptions));
                    Environment.ExitCode = success ? 0 : 1;
                    timer.Stop(); context.ExitThread(); break;
            }
        };
        timer.Start();
        Application.Run(context);
        return Environment.ExitCode;
    }

    private static void Press(byte key) { keybd_event(key, 0, 0, 0); keybd_event(key, 0, 2, 0); }
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
}
