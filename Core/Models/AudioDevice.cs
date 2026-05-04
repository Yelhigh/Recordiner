using Recordiner.Core.Enums;

namespace Recordiner.Core.Models;

/// <summary>
/// Immutable description of an audio endpoint exposed by the OS.
/// </summary>
public sealed record AudioDevice(
    string Id,
    string FriendlyName,
    AudioDeviceKind Kind,
    bool IsDefault)
{
    public override string ToString() => FriendlyName;
}
