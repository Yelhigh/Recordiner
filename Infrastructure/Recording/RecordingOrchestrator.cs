using System.IO;
using Microsoft.Extensions.Logging;
using Recordiner.Core.Abstractions;
using Recordiner.Core.Enums;
using Recordiner.Core.Models;

namespace Recordiner.Infrastructure.Recording;

/// <summary>
/// Façade that coordinates the screen recorder and one audio recorder per selected
/// device so they start and stop in lockstep, producing a single timestamped MP4
/// + one WAV per audio track.
/// </summary>
public sealed class RecordingOrchestrator : IRecordingOrchestrator
{
    private readonly ISettingsService _settings;
    private readonly IAudioRecorderFactory _audioFactory;
    private readonly IScreenRecorder _screenRecorder;
    private readonly ILogger<RecordingOrchestrator> _logger;

    private readonly List<IAudioRecorder> _activeAudio = new();
    private RecordingState _state = RecordingState.Idle;
    private DateTime? _startedAtLocal;
    private RecordingPlan? _plan;
    private bool _disposed;

    public RecordingOrchestrator(
        ISettingsService settings,
        IAudioRecorderFactory audioFactory,
        IScreenRecorder screenRecorder,
        ILogger<RecordingOrchestrator> logger)
    {
        _settings = settings;
        _audioFactory = audioFactory;
        _screenRecorder = screenRecorder;
        _logger = logger;
    }

    public RecordingState State => _state;

    public DateTime? StartedAtLocal => _startedAtLocal;

    public RecordingPlan? ActivePlan => _plan;

    public event EventHandler<RecordingStateChangedEventArgs>? StateChanged;

    public event EventHandler<RecordingTrackWarningEventArgs>? TrackWarning;

    public async Task<RecordingResult> StartAsync(
        IReadOnlyList<VideoSource> videoSources,
        IReadOnlyList<AudioDevice> audioDevices,
        CancellationToken cancellationToken = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(RecordingOrchestrator));
        if (_state is RecordingState.Recording or RecordingState.Starting)
            throw new InvalidOperationException("A recording is already in progress.");
        if (videoSources.Count == 0 && audioDevices.Count == 0)
            throw new ArgumentException("Pick at least one screen or audio source before recording.");

        SetState(RecordingState.Starting);

        var startedAt = DateTime.Now;
        var settings = _settings.Current;
        var prefix = startedAt.ToString("yyyy-MM-dd_HH-mm-ss");
        var sessionFolder = settings.UseSessionFolders
            ? Path.Combine(settings.OutputFolder, prefix)
            : settings.OutputFolder;
        Directory.CreateDirectory(sessionFolder);

        var embedded = !string.IsNullOrEmpty(settings.EmbeddedAudioDeviceId)
            ? audioDevices.FirstOrDefault(a => a.Id == settings.EmbeddedAudioDeviceId)
            : null;

        _plan = new RecordingPlan(startedAt, sessionFolder, prefix, videoSources, audioDevices, embedded, settings);
        _startedAtLocal = startedAt;

        try
        {
            if (videoSources.Count > 0)
            {
                var screenFile = ResolveFilePath(sessionFolder, settings, prefix, "screen", "mp4");
                await _screenRecorder.StartAsync(videoSources, screenFile, settings, embedded, cancellationToken).ConfigureAwait(false);
            }

            foreach (var device in audioDevices)
            {
                var label = device.Kind == AudioDeviceKind.Render ? "system" : "mic";
                var safeName = SanitizeFileName(device.FriendlyName);
                var audioFile = ResolveFilePath(sessionFolder, settings, prefix, $"{label}_{safeName}", "wav");
                var recorder = _audioFactory.Create(device, audioFile, settings);
                recorder.Warning += OnRecorderWarning;
                _activeAudio.Add(recorder);
                await recorder.StartAsync(cancellationToken).ConfigureAwait(false);
            }

            SetState(RecordingState.Recording);
            return new RecordingResult(startedAt, startedAt, TimeSpan.Zero, Array.Empty<RecordingArtifact>());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start recording.");
            SetState(RecordingState.Failed, ex.Message);
            await SafeStopAllAsync().ConfigureAwait(false);
            return new RecordingResult(startedAt, DateTime.Now, TimeSpan.Zero, Array.Empty<RecordingArtifact>(), ex.Message);
        }
    }

    public async Task<RecordingResult?> StopAsync()
    {
        if (_state is not RecordingState.Recording and not RecordingState.Starting) return null;

        SetState(RecordingState.Stopping);
        var ended = DateTime.Now;
        var artifacts = new List<RecordingArtifact>();
        string? error = null;

        try
        {
            await _screenRecorder.StopAsync().ConfigureAwait(false);
            if (!string.IsNullOrEmpty(_screenRecorder.OutputFile) && File.Exists(_screenRecorder.OutputFile))
                artifacts.Add(BuildArtifact("Screen", _screenRecorder.OutputFile));

            await Task.WhenAll(_activeAudio.Select(static r => r.StopAsync())).ConfigureAwait(false);
            var silentTracks = new List<string>();
            foreach (var rec in _activeAudio)
            {
                if (!rec.HasReceivedAudio)
                {
                    silentTracks.Add(rec.Device.FriendlyName);
                    continue;
                }

                if (File.Exists(rec.OutputFile))
                {
                    var label = rec.Device.Kind == AudioDeviceKind.Render ? "System" : "Mic";
                    artifacts.Add(BuildArtifact($"{label}: {rec.Device.FriendlyName}", rec.OutputFile));
                }
            }

            if (silentTracks.Count > 0)
            {
                var devices = string.Join(", ", silentTracks);
                error = error is null
                    ? $"No audio was captured from: {devices}. The device may be held in ASIO exclusive mode by another app."
                    : error + $" Also, no audio captured from: {devices}.";
                _logger.LogWarning(
                    "Recording finished with {Count} silent track(s): {Devices}",
                    silentTracks.Count, devices);
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            _logger.LogError(ex, "Stopping recording failed.");
        }
        finally
        {
            foreach (var rec in _activeAudio)
            {
                try { rec.Warning -= OnRecorderWarning; } catch { }
                try { await rec.DisposeAsync().ConfigureAwait(false); } catch { }
            }
            _activeAudio.Clear();
        }

        SetState(error is null ? RecordingState.Idle : RecordingState.Failed, error);
        var startedAt = _startedAtLocal ?? ended;
        _startedAtLocal = null;
        return new RecordingResult(startedAt, ended, ended - startedAt, artifacts, error);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await SafeStopAllAsync().ConfigureAwait(false);
        await _screenRecorder.DisposeAsync().ConfigureAwait(false);
    }

    private async Task SafeStopAllAsync()
    {
        try { await _screenRecorder.StopAsync().ConfigureAwait(false); } catch { }
        foreach (var rec in _activeAudio)
        {
            try { rec.Warning -= OnRecorderWarning; } catch { }
            try { await rec.StopAsync().ConfigureAwait(false); } catch { }
            try { await rec.DisposeAsync().ConfigureAwait(false); } catch { }
        }
        _activeAudio.Clear();
    }

    private void OnRecorderWarning(object? sender, AudioRecorderWarningEventArgs e)
    {
        try
        {
            TrackWarning?.Invoke(this, new RecordingTrackWarningEventArgs(e.Kind, e.Device, e.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "TrackWarning subscriber threw for {Device}", e.Device.FriendlyName);
        }
    }

    private static RecordingArtifact BuildArtifact(string label, string path)
    {
        long size = 0;
        try { size = new FileInfo(path).Length; } catch { }
        return new RecordingArtifact(label, path, size);
    }

    private void SetState(RecordingState state, string? message = null)
    {
        _state = state;
        StateChanged?.Invoke(this, new RecordingStateChangedEventArgs(state, message));
    }

    private static string ResolveFilePath(string sessionFolder, AppSettings settings, string prefix, string suffix, string ext)
    {
        return settings.UseSessionFolders
            ? Path.Combine(sessionFolder, $"{suffix}.{ext}")
            : Path.Combine(sessionFolder, $"{prefix}_{suffix}.{ext}");
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var span = name.AsSpan();
        Span<char> buffer = stackalloc char[span.Length];
        var i = 0;
        foreach (var c in span)
        {
            if (Array.IndexOf(invalid, c) >= 0 || c == ' ') buffer[i++] = '-';
            else buffer[i++] = c;
        }
        return new string(buffer);
    }
}
