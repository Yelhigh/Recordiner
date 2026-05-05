using Recordiner.Core.Models;

namespace Recordiner.Core.Abstractions;

/// <summary>
/// Records one or more video sources (displays/windows) to a single MP4 file.
/// Audio is intentionally captured by separate <see cref="IAudioRecorder"/> tracks.
/// </summary>
public interface IScreenRecorder : IAsyncDisposable
{
    string OutputFile { get; }

    Task StartAsync(
        IReadOnlyList<VideoSource> sources,
        string outputFile,
        AppSettings settings,
        AudioDevice? embeddedAudioDevice = null,
        CancellationToken cancellationToken = default);

    Task StopAsync();

    event EventHandler<string>? Failed;
}
