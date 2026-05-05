namespace Recordiner.Core.Models;

/// <summary>
/// A snapshot of everything the orchestrator needs to start a recording.
/// Built from <see cref="AppSettings"/> + the user's current selections.
/// </summary>
public sealed record RecordingPlan(
    DateTime StartedAtLocal,
    string SessionFolder,
    string FileNamePrefix,
    IReadOnlyList<VideoSource> VideoSources,
    IReadOnlyList<AudioDevice> AudioDevices,
    AudioDevice? EmbeddedAudioDevice,
    AppSettings Settings);
