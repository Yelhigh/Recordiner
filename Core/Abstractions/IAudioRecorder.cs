using Recordiner.Core.Models;

namespace Recordiner.Core.Abstractions;

/// <summary>
/// Describes a recoverable problem detected on a single audio track during
/// recording, e.g. the device never produces samples because another app holds
/// it in ASIO exclusive mode.
/// </summary>
public sealed record AudioRecorderWarningEventArgs(
    AudioRecorderWarningKind Kind,
    AudioDevice Device,
    string Message);

public enum AudioRecorderWarningKind
{
    /// <summary>No bytes have arrived from WASAPI long after capture started.</summary>
    NoSignal
}

/// <summary>
/// Records the audio of a single device to a single WAV file.
/// One instance per recording track.
/// </summary>
public interface IAudioRecorder : IAsyncDisposable
{
    AudioDevice Device { get; }

    string OutputFile { get; }

    long BytesWritten { get; }

    /// <summary>True once at least one non-empty buffer has been written to disk.</summary>
    bool HasReceivedAudio { get; }

    /// <summary>
    /// Raised at most once per warning kind from a background thread. Subscribers
    /// must marshal to the UI thread themselves.
    /// </summary>
    event EventHandler<AudioRecorderWarningEventArgs>? Warning;

    Task StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync();
}
