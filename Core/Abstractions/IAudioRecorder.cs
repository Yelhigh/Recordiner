using Recordiner.Core.Models;

namespace Recordiner.Core.Abstractions;

/// <summary>
/// Records the audio of a single device to a single WAV file.
/// One instance per recording track.
/// </summary>
public interface IAudioRecorder : IAsyncDisposable
{
    AudioDevice Device { get; }

    string OutputFile { get; }

    long BytesWritten { get; }

    Task StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync();
}
