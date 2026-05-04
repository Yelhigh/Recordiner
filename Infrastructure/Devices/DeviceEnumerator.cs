using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Recordiner.Core.Abstractions;
using Recordiner.Core.Enums;
using Recordiner.Infrastructure.Audio;
using ScreenRecorderLib;
using AudioDevice = Recordiner.Core.Models.AudioDevice;
using VideoSource = Recordiner.Core.Models.VideoSource;

namespace Recordiner.Infrastructure.Devices;

/// <summary>
/// Combines NAudio (audio endpoints, hot-plug events) with ScreenRecorderLib
/// (display + window enumeration) into one abstraction.
/// </summary>
public sealed class DeviceEnumerator : IDeviceEnumerator, IMMNotificationClient, IDisposable
{
    private readonly MMDeviceEnumerator _audio = AudioDeviceCatalog.CreateEnumerator();
    private bool _disposed;

    public DeviceEnumerator()
    {
        _audio.RegisterEndpointNotificationCallback(this);
    }

    public event EventHandler? DevicesChanged;

    public IReadOnlyList<AudioDevice> GetAudioDevices() => AudioDeviceCatalog.Snapshot(_audio);

    public IReadOnlyList<VideoSource> GetVideoSources()
    {
        var list = new List<VideoSource>();

        try
        {
            var displays = Recorder.GetDisplays();
            var primary = Recorder.GetDisplays().FirstOrDefault();
            for (var i = 0; i < displays.Count; i++)
            {
                var d = displays[i];
                var isPrimary = i == 0;
                var dims = TryGetDimensions(new DisplayRecordingSource(d.DeviceName));
                list.Add(new VideoSource(
                    Id: $"display::{d.DeviceName}",
                    FriendlyName: $"{(string.IsNullOrWhiteSpace(d.FriendlyName) ? $"Display {i + 1}" : d.FriendlyName)} ({d.DeviceName})",
                    Kind: VideoSourceKind.Display,
                    DeviceName: d.DeviceName,
                    WindowHandle: 0,
                    Width: dims.Width,
                    Height: dims.Height,
                    IsPrimary: isPrimary));
            }
        }
        catch
        {
        }

        try
        {
            foreach (var w in Recorder.GetWindows())
            {
                if (string.IsNullOrWhiteSpace(w.Title)) continue;
                list.Add(new VideoSource(
                    Id: $"window::{w.Handle.ToInt64()}",
                    FriendlyName: w.Title,
                    Kind: VideoSourceKind.Window,
                    DeviceName: string.Empty,
                    WindowHandle: w.Handle,
                    Width: 0,
                    Height: 0,
                    IsPrimary: false));
            }
        }
        catch
        {
        }

        return list;
    }

    private static (int Width, int Height) TryGetDimensions(RecordingSourceBase source)
    {
        try
        {
            var dims = Recorder.GetOutputDimensionsForRecordingSources(new[] { source });
            return ((int)dims.CombinedOutputSize.Width, (int)dims.CombinedOutputSize.Height);
        }
        catch
        {
            return (0, 0);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _audio.UnregisterEndpointNotificationCallback(this); } catch { }
        _audio.Dispose();
    }

    void IMMNotificationClient.OnDeviceStateChanged(string deviceId, DeviceState newState) => Notify();
    void IMMNotificationClient.OnDeviceAdded(string pwstrDeviceId) => Notify();
    void IMMNotificationClient.OnDeviceRemoved(string deviceId) => Notify();
    void IMMNotificationClient.OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => Notify();
    void IMMNotificationClient.OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    private void Notify() => DevicesChanged?.Invoke(this, EventArgs.Empty);
}
