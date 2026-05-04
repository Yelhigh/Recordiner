using Recordiner.Core.Enums;

namespace Recordiner.Core.Models;

/// <summary>
/// Immutable description of a screen recording source: a display or a window.
/// </summary>
public sealed record VideoSource(
    string Id,
    string FriendlyName,
    VideoSourceKind Kind,
    string DeviceName,
    nint WindowHandle,
    int Width,
    int Height,
    bool IsPrimary)
{
    public override string ToString() => FriendlyName;
}
