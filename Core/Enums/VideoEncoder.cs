namespace Recordiner.Core.Enums;

public enum VideoEncoder
{
    /// <summary>Pick best available hardware encoder, fall back to software.</summary>
    Auto,
    H264,
    H265
}
