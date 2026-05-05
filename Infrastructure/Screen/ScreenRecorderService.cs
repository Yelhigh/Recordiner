using System.IO;
using Microsoft.Extensions.Logging;
using Recordiner.Core.Abstractions;
using Recordiner.Core.Enums;
using ScreenRecorderLib;
using AppSettings = Recordiner.Core.Models.AppSettings;
using AudioDevice = Recordiner.Core.Models.AudioDevice;
using VideoSource = Recordiner.Core.Models.VideoSource;
using CoreVideoEncoder = Recordiner.Core.Enums.VideoEncoder;

namespace Recordiner.Infrastructure.Screen;

/// <summary>
/// Wraps <see cref="ScreenRecorderLib.Recorder"/> to record one or more screen
/// or window sources to a single MP4 file. Audio is intentionally disabled
/// because audio is captured per-device by <see cref="IAudioRecorder"/>s.
/// </summary>
public sealed class ScreenRecorderService : IScreenRecorder
{
    private readonly ILogger<ScreenRecorderService> _logger;
    private Recorder? _recorder;
    private TaskCompletionSource<bool>? _recordingStartedTcs;
    private TaskCompletionSource<RecorderStopOutcome>? _recordingFinishedTcs;
    private bool _disposed;

    public ScreenRecorderService(ILogger<ScreenRecorderService> logger)
    {
        _logger = logger;
    }

    public string OutputFile { get; private set; } = string.Empty;

    public event EventHandler<string>? Failed;

    public Task StartAsync(
        IReadOnlyList<VideoSource> sources,
        string outputFile,
        AppSettings settings,
        AudioDevice? embeddedAudioDevice = null,
        CancellationToken cancellationToken = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ScreenRecorderService));
        if (sources is null || sources.Count == 0)
            throw new ArgumentException("At least one video source is required.", nameof(sources));

        OutputFile = outputFile;
        var folder = Path.GetDirectoryName(outputFile);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        var options = BuildOptions(sources, settings, embeddedAudioDevice);

        _recordingStartedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _recordingFinishedTcs = new TaskCompletionSource<RecorderStopOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

        _recorder = Recorder.CreateRecorder(options);
        _recorder.OnStatusChanged += OnStatusChanged;
        _recorder.OnRecordingComplete += OnRecordingComplete;
        _recorder.OnRecordingFailed += OnRecordingFailed;
        _recorder.Record(outputFile);

        _logger.LogInformation("Screen recording starting: {File} ({Sources} source(s))", outputFile, sources.Count);
        return _recordingStartedTcs.Task;
    }

    public async Task StopAsync()
    {
        if (_recorder is null) return;
        try
        {
            _recorder.Stop();
            if (_recordingFinishedTcs is not null)
                await _recordingFinishedTcs.Task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Stopping screen recorder failed");
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed) return ValueTask.CompletedTask;
        _disposed = true;
        try
        {
            if (_recorder is not null)
            {
                _recorder.OnStatusChanged -= OnStatusChanged;
                _recorder.OnRecordingComplete -= OnRecordingComplete;
                _recorder.OnRecordingFailed -= OnRecordingFailed;
                _recorder.Dispose();
                _recorder = null;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Disposing screen recorder failed");
        }
        return ValueTask.CompletedTask;
    }

    private static RecorderOptions BuildOptions(IReadOnlyList<VideoSource> sources, AppSettings settings, AudioDevice? embedded)
    {
        var recordingSources = new List<RecordingSourceBase>(sources.Count);
        foreach (var s in sources)
        {
            switch (s.Kind)
            {
                case VideoSourceKind.Display:
                    recordingSources.Add(new DisplayRecordingSource(s.DeviceName)
                    {
                        IsCursorCaptureEnabled = settings.CaptureCursor,
                        RecorderApi = RecorderApi.WindowsGraphicsCapture
                    });
                    break;
                case VideoSourceKind.Window:
                    recordingSources.Add(new WindowRecordingSource(s.WindowHandle)
                    {
                        IsCursorCaptureEnabled = settings.CaptureCursor
                    });
                    break;
            }
        }

        var (bitrate, quality) = QualityPreset(settings.VideoQuality);

        IVideoEncoder encoder = settings.VideoEncoder switch
        {
            CoreVideoEncoder.H265 => new H265VideoEncoder { BitrateMode = H265BitrateControlMode.Quality, EncoderProfile = H265Profile.Main },
            _ => new H264VideoEncoder { BitrateMode = H264BitrateControlMode.Quality, EncoderProfile = H264Profile.High }
        };

        return new RecorderOptions
        {
            SourceOptions = new SourceOptions { RecordingSources = recordingSources },
            VideoEncoderOptions = new VideoEncoderOptions
            {
                Encoder = encoder,
                Bitrate = bitrate,
                Framerate = settings.FrameRate,
                Quality = quality,
                IsHardwareEncodingEnabled = true,
                IsMp4FastStartEnabled = true,
                IsFixedFramerate = false
            },
            AudioOptions = BuildAudioOptions(embedded),
            MouseOptions = new MouseOptions
            {
                IsMousePointerEnabled = settings.CaptureCursor,
                IsMouseClicksDetected = settings.HighlightMouseClicks,
                MouseClickDetectionMode = MouseDetectionMode.Polling
            },
            OutputOptions = new OutputOptions
            {
                RecorderMode = RecorderMode.Video,
                Stretch = StretchMode.Uniform
            },
            LogOptions = new LogOptions { IsLogEnabled = false }
        };
    }

    private static AudioOptions BuildAudioOptions(AudioDevice? embedded)
    {
        if (embedded is null)
        {
            return new AudioOptions { IsAudioEnabled = false };
        }

        var opts = new AudioOptions
        {
            IsAudioEnabled = true,
            Bitrate = AudioBitrate.bitrate_192kbps,
            Channels = AudioChannels.Stereo,
            IsOutputDeviceEnabled = embedded.Kind == Recordiner.Core.Enums.AudioDeviceKind.Render,
            IsInputDeviceEnabled = embedded.Kind == Recordiner.Core.Enums.AudioDeviceKind.Capture,
        };

        if (embedded.Kind == Recordiner.Core.Enums.AudioDeviceKind.Render)
            opts.AudioOutputDevice = embedded.Id;
        else
            opts.AudioInputDevice = embedded.Id;

        return opts;
    }

    private static (int bitrate, int quality) QualityPreset(VideoQualityPreset preset) => preset switch
    {
        VideoQualityPreset.Source => (60_000_000, 95),
        VideoQualityPreset.High => (25_000_000, 85),
        VideoQualityPreset.Medium => (12_000_000, 75),
        VideoQualityPreset.Low => (6_000_000, 60),
        _ => (25_000_000, 85)
    };

    private void OnStatusChanged(object? sender, RecordingStatusEventArgs e)
    {
        if (e.Status == RecorderStatus.Recording)
            _recordingStartedTcs?.TrySetResult(true);
    }

    private void OnRecordingComplete(object? sender, RecordingCompleteEventArgs e)
    {
        _recordingStartedTcs?.TrySetResult(true);
        _recordingFinishedTcs?.TrySetResult(new RecorderStopOutcome(true, e.FilePath, null));
    }

    private void OnRecordingFailed(object? sender, RecordingFailedEventArgs e)
    {
        Failed?.Invoke(this, e.Error);
        _recordingStartedTcs?.TrySetException(new InvalidOperationException(e.Error));
        _recordingFinishedTcs?.TrySetResult(new RecorderStopOutcome(false, e.FilePath, e.Error));
        _logger.LogError("Screen recording failed: {Error}", e.Error);
    }

    private readonly record struct RecorderStopOutcome(bool Success, string FilePath, string? Error);
}
