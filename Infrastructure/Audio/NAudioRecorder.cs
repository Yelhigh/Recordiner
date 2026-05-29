using System.IO;
using Microsoft.Extensions.Logging;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Recordiner.Core.Abstractions;
using Recordiner.Core.Enums;
using Recordiner.Core.Models;

namespace Recordiner.Infrastructure.Audio;

/// <summary>
/// Records a single audio device to a single WAV file at the device's native
/// mix format ("source quality" - no resampling, no quantization).
/// Uses WASAPI loopback for render devices and WASAPI capture for microphones.
///
/// Includes a silence watchdog: if no buffer arrives within
/// <see cref="SilenceWarningThresholdMs"/> ms of capture start, a
/// <see cref="AudioRecorderWarningKind.NoSignal"/> warning is raised. This is
/// the classic symptom of another process holding the device in ASIO exclusive
/// mode (DAWs like FL Studio / Cubase / Ableton on RME, Focusrite, MOTU, etc.)
/// where audio bypasses the Windows audio engine entirely and never reaches
/// WASAPI loopback.
/// </summary>
public sealed class NAudioRecorder : IAudioRecorder
{
    private const int SilenceWarningThresholdMs = 3000;

    private readonly ILogger<NAudioRecorder> _logger;
    private readonly MMDeviceEnumerator _enumerator;
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _gate = new();

    private MMDevice? _mmDevice;
    private IWaveIn? _capture;
    private WaveFileWriter? _writer;
    private System.Threading.Timer? _silenceWatchdog;
    private long _bytesWritten;
    private int _warningRaised;
    private bool _started;
    private bool _disposed;

    public NAudioRecorder(AudioDevice device, string outputFile, AppSettings settings, ILogger<NAudioRecorder> logger)
    {
        Device = device;
        OutputFile = outputFile;
        Settings = settings;
        _logger = logger;
        _enumerator = AudioDeviceCatalog.CreateEnumerator();
    }

    public AudioDevice Device { get; }

    public string OutputFile { get; }

    public AppSettings Settings { get; }

    public long BytesWritten => Interlocked.Read(ref _bytesWritten);

    public bool HasReceivedAudio => Interlocked.Read(ref _bytesWritten) > 0;

    public event EventHandler<AudioRecorderWarningEventArgs>? Warning;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_started) return Task.CompletedTask;
        _started = true;

        _mmDevice = AudioDeviceCatalog.FindById(_enumerator, Device.Id)
            ?? throw new InvalidOperationException($"Audio device '{Device.FriendlyName}' is no longer available.");

        _capture = Device.Kind switch
        {
            AudioDeviceKind.Render => new WasapiLoopbackCapture(_mmDevice),
            AudioDeviceKind.Capture => new WasapiCapture(_mmDevice),
            _ => throw new NotSupportedException()
        };

        var folder = Path.GetDirectoryName(OutputFile);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        _writer = new WaveFileWriter(OutputFile, _capture.WaveFormat);
        _capture.DataAvailable += OnDataAvailable;
        _capture.RecordingStopped += OnRecordingStopped;
        _capture.StartRecording();

        _silenceWatchdog = new System.Threading.Timer(
            CheckForSilence, state: null,
            dueTime: SilenceWarningThresholdMs, period: Timeout.Infinite);

        _logger.LogInformation(
            "Started audio recording: {Device} -> {File} ({Format})",
            Device.FriendlyName, OutputFile, _capture.WaveFormat);

        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        if (!_started || _disposed) return Task.CompletedTask;
        IWaveIn? capture;
        lock (_gate) { capture = _capture; }

        if (capture is null) return Task.CompletedTask;
        try { capture.StopRecording(); }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "StopRecording failed for {Device}", Device.FriendlyName);
            _stopped.TrySetResult();
        }
        return _stopped.Task;
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        WaveFileWriter? writer;
        lock (_gate) { writer = _writer; }
        if (writer is null || e.BytesRecorded <= 0) return;

        try
        {
            writer.Write(e.Buffer, 0, e.BytesRecorded);
            if (Interlocked.Add(ref _bytesWritten, e.BytesRecorded) == e.BytesRecorded)
            {
                DisposeWatchdog();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Audio write failed for {Device}", Device.FriendlyName);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        try
        {
            DisposeWatchdog();

            WaveFileWriter? writer;
            lock (_gate)
            {
                writer = _writer;
                _writer = null;
            }
            writer?.Flush();
            writer?.Dispose();
            _logger.LogInformation("Stopped audio recording: {Device} ({Bytes:N0} bytes)",
                Device.FriendlyName, BytesWritten);

            // A WAV with zero data bytes is at best confusing (most players
            // refuse to open it) and at worst misleading - it suggests we
            // captured something when we didn't. Drop it so the artifact list
            // reflects what's actually usable on disk.
            if (BytesWritten == 0 && File.Exists(OutputFile))
            {
                try
                {
                    File.Delete(OutputFile);
                    _logger.LogWarning(
                        "Deleted empty WAV for {Device}: no samples were captured. " +
                        "The device may be held by an ASIO-exclusive application.",
                        Device.FriendlyName);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not delete empty WAV at {File}", OutputFile);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Finalizing audio file failed for {Device}", Device.FriendlyName);
        }
        finally
        {
            _stopped.TrySetResult();
        }
    }

    private void CheckForSilence(object? state)
    {
        if (_disposed) return;
        if (Interlocked.Read(ref _bytesWritten) > 0) return;
        if (Interlocked.Exchange(ref _warningRaised, 1) != 0) return;

        var msg =
            $"No audio detected on \"{Device.FriendlyName}\" after " +
            $"{SilenceWarningThresholdMs / 1000}s. If another app is using this device " +
            "in ASIO exclusive mode (e.g. a DAW), it bypasses Windows audio and WASAPI " +
            "loopback receives nothing. Enable hardware loopback (e.g. RME TotalMix FX) " +
            "or switch the source app to a WDM/WASAPI driver.";

        _logger.LogWarning("Silence watchdog tripped for {Device}: {File}", Device.FriendlyName, OutputFile);

        try
        {
            Warning?.Invoke(this, new AudioRecorderWarningEventArgs(
                AudioRecorderWarningKind.NoSignal, Device, msg));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Warning handler threw for {Device}", Device.FriendlyName);
        }
    }

    private void DisposeWatchdog()
    {
        var watchdog = Interlocked.Exchange(ref _silenceWatchdog, null);
        watchdog?.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        try { await StopAsync().ConfigureAwait(false); }
        catch { }

        DisposeWatchdog();

        if (_capture is not null)
        {
            _capture.DataAvailable -= OnDataAvailable;
            _capture.RecordingStopped -= OnRecordingStopped;
            _capture.Dispose();
            _capture = null;
        }

        _mmDevice?.Dispose();
        _enumerator.Dispose();
    }
}
