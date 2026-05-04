using NAudio.CoreAudioApi;
using Recordiner.Core.Abstractions;
using Recordiner.Core.Models;

namespace Recordiner.Infrastructure.Audio;

/// <summary>
/// Polls the WASAPI peak meter for each monitored device on a background timer
/// and raises <see cref="LevelsChanged"/> at ~16Hz. The <see cref="AudioMeterInformation"/>
/// COM interface is queried once per device at <see cref="Start"/>; devices that
/// don't expose it (some virtual / Bluetooth endpoints throw InvalidCastException)
/// are silently skipped instead of being re-queried every tick.
/// One batched event per tick keeps UI dispatcher load bounded regardless of how
/// many devices are being watched.
/// </summary>
public sealed class AudioMeterMonitor : IAudioMeterMonitor
{
    private const int TimerPeriodMs = 60;

    private readonly object _gate = new();
    private readonly MMDeviceEnumerator _enumerator = AudioDeviceCatalog.CreateEnumerator();
    private readonly Dictionary<string, MeteredDevice> _devices = new(StringComparer.Ordinal);

    private System.Threading.Timer? _timer;
    private bool _disposed;

    public event EventHandler<AudioLevelsSnapshotEventArgs>? LevelsChanged;

    public void Start(IEnumerable<AudioDevice> devices)
    {
        if (_disposed) return;
        lock (_gate)
        {
            DisposeDevicesLocked();

            foreach (var d in devices)
            {
                var mm = AudioDeviceCatalog.FindById(_enumerator, d.Id);
                if (mm is null) continue;

                AudioMeterInformation? meter = null;
                try { meter = mm.AudioMeterInformation; }
                catch
                {
                    // Some virtual / Bluetooth / HDMI endpoints don't implement
                    // IAudioMeterInformation; we keep the entry but Meter stays null
                    // so the UI still shows the device with a flat 0 bar.
                }

                _devices[d.Id] = new MeteredDevice(mm, meter);
            }

            _timer ??= new System.Threading.Timer(Tick, state: null, dueTime: 0, period: TimerPeriodMs);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            DisposeDevicesLocked();
        }
    }

    private void Tick(object? state)
    {
        var handler = LevelsChanged;
        if (handler is null) return;

        KeyValuePair<string, MeteredDevice>[] snapshot;
        lock (_gate)
        {
            if (_devices.Count == 0) return;
            snapshot = _devices.ToArray();
        }

        var levels = new Dictionary<string, float>(snapshot.Length, StringComparer.Ordinal);
        foreach (var kv in snapshot)
        {
            float peak = 0f;
            var meter = kv.Value.Meter;
            if (meter is not null)
            {
                try { peak = meter.MasterPeakValue; }
                catch { peak = 0f; }
            }
            levels[kv.Key] = peak;
        }

        handler.Invoke(this, new AudioLevelsSnapshotEventArgs(levels));
    }

    private void DisposeDevicesLocked()
    {
        foreach (var entry in _devices.Values)
        {
            try { entry.Device.Dispose(); } catch { }
        }
        _devices.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _enumerator.Dispose();
    }

    private readonly record struct MeteredDevice(MMDevice Device, AudioMeterInformation? Meter);
}
