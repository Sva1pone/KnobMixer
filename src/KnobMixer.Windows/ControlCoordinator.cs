namespace KnobMixer.Windows;

public sealed class ControlCoordinator(AudioController controller)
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
            default: return false;
        }
        return true;
    }
}
