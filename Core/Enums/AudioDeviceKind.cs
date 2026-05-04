namespace Recordiner.Core.Enums;

public enum AudioDeviceKind
{
    /// <summary>
    /// A playback (output) device. Captured via WASAPI loopback to record what the user hears.
    /// </summary>
    Render,

    /// <summary>
    /// A capture (input) device such as a microphone.
    /// </summary>
    Capture
}
