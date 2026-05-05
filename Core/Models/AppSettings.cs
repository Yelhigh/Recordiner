using Recordiner.Core.Enums;

namespace Recordiner.Core.Models;

/// <summary>
/// Persisted application preferences. Mutable so settings UI can data-bind directly.
/// </summary>
public sealed class AppSettings
{
    public string OutputFolder { get; set; } = @"E:\Recordings";

    public VideoQualityPreset VideoQuality { get; set; } = VideoQualityPreset.Source;

    public VideoEncoder VideoEncoder { get; set; } = VideoEncoder.Auto;

    public int FrameRate { get; set; } = 60;

    public bool CaptureCursor { get; set; } = true;

    public bool HighlightMouseClicks { get; set; } = false;

    public int AudioSampleRate { get; set; } = 48_000;

    public int AudioBitsPerSample { get; set; } = 24;

    /// <summary>
    /// When true, each recording is placed in its own timestamped folder.
    /// When false, files share a timestamp prefix and live directly under <see cref="OutputFolder"/>.
    /// </summary>
    public bool UseSessionFolders { get; set; } = true;

    public string? GlobalHotkey { get; set; } = "Ctrl+Alt+R";

    public IList<string> SelectedAudioDeviceIds { get; set; } = new List<string>();

    public IList<string> SelectedVideoSourceIds { get; set; } = new List<string>();

    public string? PreferredVideoSourceId { get; set; }

    /// <summary>
    /// Optional. The ID of the audio device whose stream is muxed directly into
    /// the screen recording's MP4 (so the .mp4 has audio). The same device is
    /// still recorded to its own WAV for editing.
    /// </summary>
    public string? EmbeddedAudioDeviceId { get; set; }
}
