using KnobMixer.Core;

namespace KnobMixer.Windows;

public sealed class ControlCoordinator(AudioController controller, IMediaController? media = null)
{
    public bool Dispatch(ControlInput input)
    {
        switch (input.Kind)
        {
            case ControlInputKind.VolumeUp: controller.ChangeVolume(1); break;
            case ControlInputKind.VolumeDown: controller.ChangeVolume(-1); break;
            case ControlInputKind.ToggleMute: controller.ToggleMute(); break;
            case ControlInputKind.GroupMute: controller.ToggleMute(input.GroupId); break;
            case ControlInputKind.ApplicationMute:
                if (input.Application is not { } muted) return false;
                controller.ToggleApplicationMute(muted.ApplicationKey, muted.ApplicationName); break;
            case ControlInputKind.DuckStart:
                controller.BeginDuck(input.Token!, input.GroupId, input.Application?.ApplicationKey, input.Application?.ApplicationName,
                    input.Application?.DuckPercent ?? 20); break;
            case ControlInputKind.DuckEnd: controller.EndDuck(input.Token!); break;
            case ControlInputKind.CycleForward: controller.CycleApplication(1); break;
            case ControlInputKind.CycleBackward: controller.CycleApplication(-1); break;
            case ControlInputKind.CommitApplication: controller.CommitApplication(); break;
            case ControlInputKind.NextTrack: if (media is null) return false; media.Request(MediaCommand.Next); break;
            case ControlInputKind.PreviousTrack: if (media is null) return false; media.Request(MediaCommand.Previous); break;
            case ControlInputKind.TogglePlayback: if (media is null) return false; media.Request(MediaCommand.TogglePlayback); break;
            case ControlInputKind.PausePlayback: if (media is null) return false; media.Request(MediaCommand.Pause); break;
            default: return false;
        }
        return true;
    }
}
