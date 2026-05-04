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
/// </summary>
public sealed class NAudioRecorder : IAudioRecorder
{
    private readonly ILogger<NAudioRecorder> _logger;
    private readonly MMDeviceEnumerator _enumerator;
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _gate = new();

    private MMDevice? _mmDevice;
    private IWaveIn? _capture;
    private WaveFileWriter? _writer;
    private long _bytesWritten;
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
            Interlocked.Add(ref _bytesWritten, e.BytesRecorded);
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

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;

        try { await StopAsync().ConfigureAwait(false); }
        catch { }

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
