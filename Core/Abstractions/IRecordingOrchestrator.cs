using Recordiner.Core.Enums;
using Recordiner.Core.Models;

namespace Recordiner.Core.Abstractions;

public sealed record RecordingStateChangedEventArgs(RecordingState State, string? Message = null);

/// <summary>
/// In-flight, non-fatal problem on one track (e.g. WASAPI loopback receiving no
/// samples because another app is holding the device in ASIO exclusive mode).
/// The recording itself continues; the UI is expected to surface the message.
/// </summary>
public sealed record RecordingTrackWarningEventArgs(AudioRecorderWarningKind Kind, AudioDevice Device, string Message);

/// <summary>
/// Coordinates a screen recorder and any number of audio recorders so they
/// start and stop in lockstep, producing one MP4 + one WAV per audio track.
/// </summary>
public interface IRecordingOrchestrator : IAsyncDisposable
{
    RecordingState State { get; }

    DateTime? StartedAtLocal { get; }

    RecordingPlan? ActivePlan { get; }

    Task<RecordingResult> StartAsync(
        IReadOnlyList<VideoSource> videoSources,
        IReadOnlyList<AudioDevice> audioDevices,
        CancellationToken cancellationToken = default);

    Task<RecordingResult?> StopAsync();

    event EventHandler<RecordingStateChangedEventArgs>? StateChanged;

    event EventHandler<RecordingTrackWarningEventArgs>? TrackWarning;
}
