namespace Recordiner.Core.Enums;

/// <summary>
/// Quality presets that map to encoder bitrate / quality settings.
/// </summary>
public enum VideoQualityPreset
{
    /// <summary>Visually lossless. Very high bitrate, large files.</summary>
    Source,
    High,
    Medium,
    Low
}
