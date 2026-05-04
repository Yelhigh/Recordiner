using Recordiner.Core.Models;

namespace Recordiner.Core.Abstractions;

/// <summary>
/// One snapshot of every monitored device's peak level (0..1).
/// Emitting a single batched event per tick keeps UI dispatcher load bounded
/// regardless of how many devices are being watched.
/// </summary>
public sealed record AudioLevelsSnapshotEventArgs(IReadOnlyDictionary<string, float> Levels);

/// <summary>
/// Reports a real-time peak level (0..1) per device so the UI can show
/// which sources are currently producing sound, even when not recording.
/// </summary>
public interface IAudioMeterMonitor : IDisposable
{
    void Start(IEnumerable<AudioDevice> devices);

    void Stop();

    event EventHandler<AudioLevelsSnapshotEventArgs>? LevelsChanged;
}
