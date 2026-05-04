using Recordiner.Core.Models;

namespace Recordiner.Core.Abstractions;

/// <summary>
/// Discovers the audio and video sources currently available on this machine.
/// </summary>
public interface IDeviceEnumerator
{
    IReadOnlyList<AudioDevice> GetAudioDevices();

    IReadOnlyList<VideoSource> GetVideoSources();

    event EventHandler? DevicesChanged;
}
