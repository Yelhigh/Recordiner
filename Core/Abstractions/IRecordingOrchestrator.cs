using Recordiner.Core.Enums;
using Recordiner.Core.Models;

namespace Recordiner.Core.Abstractions;

public sealed record RecordingStateChangedEventArgs(RecordingState State, string? Message = null);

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
}
