using NAudio.CoreAudioApi;
using Recordiner.Core.Models;
using Recordiner.Core.Enums;

namespace Recordiner.Infrastructure.Audio;

/// <summary>
/// Centralizes lookup from our <see cref="AudioDevice"/> Ids to live NAudio
/// <see cref="MMDevice"/> handles. The OS-given Endpoint Id is stable.
/// </summary>
internal static class AudioDeviceCatalog
{
    public static MMDeviceEnumerator CreateEnumerator() => new();

    public static MMDevice? FindById(MMDeviceEnumerator enumerator, string id)
    {
        try { return enumerator.GetDevice(id); }
        catch { return null; }
    }

    public static IReadOnlyList<AudioDevice> Snapshot(MMDeviceEnumerator enumerator)
    {
        var list = new List<AudioDevice>();
        var defaultRender = TryGetDefault(enumerator, DataFlow.Render);
        var defaultCapture = TryGetDefault(enumerator, DataFlow.Capture);

        foreach (var d in enumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active))
        {
            var kind = d.DataFlow == DataFlow.Render ? AudioDeviceKind.Render : AudioDeviceKind.Capture;
            var isDefault = (kind == AudioDeviceKind.Render && d.ID == defaultRender?.ID) ||
                            (kind == AudioDeviceKind.Capture && d.ID == defaultCapture?.ID);
            list.Add(new AudioDevice(d.ID, d.FriendlyName, kind, isDefault));
        }

        list.Sort(static (a, b) =>
        {
            var k = a.Kind.CompareTo(b.Kind);
            if (k != 0) return k;
            if (a.IsDefault != b.IsDefault) return a.IsDefault ? -1 : 1;
            return string.Compare(a.FriendlyName, b.FriendlyName, StringComparison.OrdinalIgnoreCase);
        });

        return list;
    }

    private static MMDevice? TryGetDefault(MMDeviceEnumerator enumerator, DataFlow flow)
    {
        try { return enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia); }
        catch { return null; }
    }
}
