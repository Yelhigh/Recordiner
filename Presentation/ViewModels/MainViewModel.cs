using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Recordiner.Core.Abstractions;
using Recordiner.Core.Enums;
using Recordiner.Core.Models;

namespace Recordiner.Presentation.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IDeviceEnumerator _devices;
    private readonly IAudioMeterMonitor _meter;
    private readonly IRecordingOrchestrator _orchestrator;
    private readonly ISettingsService _settings;
    private readonly IUiDispatcher _ui;
    private readonly ILogger<MainViewModel> _logger;
    private readonly DispatcherTimer _elapsedTimer;
    private readonly Dictionary<string, AudioDeviceViewModel> _audioById = new(StringComparer.Ordinal);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartRecordingCommand))]
    [NotifyCanExecuteChangedFor(nameof(StopRecordingCommand))]
    private RecordingState _state = RecordingState.Idle;

    [ObservableProperty]
    private TimeSpan _elapsed;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private string? _lastRecordingFolder;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartRecordingCommand))]
    private bool _isScanningDevices;

    public MainViewModel(
        IDeviceEnumerator devices,
        IAudioMeterMonitor meter,
        IRecordingOrchestrator orchestrator,
        ISettingsService settings,
        SettingsViewModel settingsViewModel,
        IUiDispatcher ui,
        ILogger<MainViewModel> logger)
    {
        _devices = devices;
        _meter = meter;
        _orchestrator = orchestrator;
        _settings = settings;
        _ui = ui;
        _logger = logger;
        Settings = settingsViewModel;

        AudioDevices = new ObservableCollection<AudioDeviceViewModel>();
        VideoSources = new ObservableCollection<VideoSourceViewModel>();
        AudioDevices.CollectionChanged += OnSelectionListChanged;
        VideoSources.CollectionChanged += OnSelectionListChanged;

        _meter.LevelsChanged += OnLevelsChanged;
        _orchestrator.StateChanged += OnRecordingStateChanged;
        _orchestrator.TrackWarning += OnTrackWarning;
        _devices.DevicesChanged += OnDevicesChanged;

        _elapsedTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(250) };
        _elapsedTimer.Tick += (_, _) =>
        {
            if (_orchestrator.StartedAtLocal is { } start)
                Elapsed = DateTime.Now - start;
        };

        StatusMessage = "Scanning devices...";
        _ = LoadInitialAsync();
    }

    public ObservableCollection<AudioDeviceViewModel> AudioDevices { get; }

    public ObservableCollection<VideoSourceViewModel> VideoSources { get; }

    public SettingsViewModel Settings { get; }

    public bool IsIdle => State == RecordingState.Idle || State == RecordingState.Failed;

    public bool IsRecording => State == RecordingState.Recording;

    public bool IsBusy => State is RecordingState.Starting or RecordingState.Stopping;

    partial void OnStateChanged(RecordingState value)
    {
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(IsBusy));
        StartRecordingCommand.NotifyCanExecuteChanged();
        StopRecordingCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private Task RefreshDevicesAsync() => RefreshDevicesAsync(silent: false);

    private async Task LoadInitialAsync()
    {
        try { await RefreshDevicesAsync(silent: true).ConfigureAwait(true); }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Initial device scan failed.");
            ErrorMessage = ex.Message;
        }
    }

    private async Task RefreshDevicesAsync(bool silent)
    {
        if (IsScanningDevices) return;
        IsScanningDevices = true;
        if (!silent) StatusMessage = "Scanning devices...";

        try
        {
            var keepAudio = AudioDevices.Where(a => a.IsSelected).Select(a => a.Id).ToHashSet();
            var keepVideo = VideoSources.Where(v => v.IsSelected).Select(v => v.Id).ToHashSet();

            var (audioDevices, videoSources) = await Task.Run(() =>
                (_devices.GetAudioDevices(), _devices.GetVideoSources())).ConfigureAwait(true);

            _audioById.Clear();
            AudioDevices.Clear();
            var embeddedId = _settings.Current.EmbeddedAudioDeviceId;
            foreach (var d in audioDevices)
            {
                var vm = new AudioDeviceViewModel(d)
                {
                    IsSelected = keepAudio.Contains(d.Id) || _settings.Current.SelectedAudioDeviceIds.Contains(d.Id),
                    IsEmbeddedInVideo = d.Id == embeddedId
                };
                AudioDevices.Add(vm);
                _audioById[d.Id] = vm;
            }

            VideoSources.Clear();
            var hadVideoSelection = keepVideo.Count > 0 || _settings.Current.SelectedVideoSourceIds.Count > 0;
            foreach (var v in videoSources)
            {
                VideoSources.Add(new VideoSourceViewModel(v)
                {
                    IsSelected = keepVideo.Contains(v.Id)
                        || _settings.Current.SelectedVideoSourceIds.Contains(v.Id)
                        || (!hadVideoSelection && v.IsPrimary)
                });
            }

            var devicesSnapshot = AudioDevices.Select(a => a.Device).ToList();
            await Task.Run(() => _meter.Start(devicesSnapshot)).ConfigureAwait(true);

            if (StatusMessage == "Scanning devices...") StatusMessage = "Ready";
        }
        finally
        {
            IsScanningDevices = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartRecordingAsync()
    {
        _logger.LogInformation("StartRecordingAsync invoked. AudioSelected={A}, VideoSelected={V}",
            AudioDevices.Count(a => a.IsSelected), VideoSources.Count(v => v.IsSelected));
        ErrorMessage = null;
        var audio = AudioDevices.Where(a => a.IsSelected).Select(a => a.Device).ToList();
        var video = VideoSources.Where(v => v.IsSelected).Select(v => v.Source).ToList();

        if (audio.Count == 0 && video.Count == 0)
        {
            ErrorMessage = "Pick at least one screen or audio source.";
            return;
        }

        try
        {
            await _orchestrator.StartAsync(video, audio).ConfigureAwait(true);
            PersistSelections(audio, video);
            _elapsedTimer.Start();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private async Task StopRecordingAsync()
    {
        try
        {
            _elapsedTimer.Stop();
            var result = await _orchestrator.StopAsync().ConfigureAwait(true);
            if (result is { Success: true } && result.Artifacts.Count > 0)
            {
                LastRecordingFolder = Path.GetDirectoryName(result.Artifacts[0].FilePath);
                StatusMessage = $"Saved {result.Artifacts.Count} file(s) - {result.Duration:hh\\:mm\\:ss}";
            }
            else if (result is not null && !string.IsNullOrEmpty(result.ErrorMessage))
            {
                ErrorMessage = result.ErrorMessage;
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private void ToggleEmbedAudio(AudioDeviceViewModel? device)
    {
        if (device is null) return;

        var turnOn = !device.IsEmbeddedInVideo;

        foreach (var d in AudioDevices)
            d.IsEmbeddedInVideo = false;

        if (turnOn)
        {
            device.IsEmbeddedInVideo = true;
            device.IsSelected = true; // can't embed audio you don't record
            _settings.Current.EmbeddedAudioDeviceId = device.Id;
        }
        else
        {
            _settings.Current.EmbeddedAudioDeviceId = null;
        }

        _settings.Save();
    }

    [RelayCommand]
    private void OpenLastRecordingFolder()
    {
        if (string.IsNullOrEmpty(LastRecordingFolder)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = LastRecordingFolder,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private bool CanStart() => IsIdle;
    private bool CanStop() => IsRecording || State == RecordingState.Starting;

    private void OnLevelsChanged(object? sender, AudioLevelsSnapshotEventArgs e)
    {
        var levels = e.Levels;
        _ui.Post(() =>
        {
            foreach (var pair in levels)
            {
                if (_audioById.TryGetValue(pair.Key, out var vm))
                    vm.Peak = pair.Value;
            }
        });
    }

    private void OnRecordingStateChanged(object? sender, RecordingStateChangedEventArgs e)
    {
        _ui.Post(() =>
        {
            State = e.State;
            if (e.State == RecordingState.Failed && !string.IsNullOrEmpty(e.Message))
                ErrorMessage = e.Message;
            else if (e.State == RecordingState.Recording)
                StatusMessage = "Recording...";
            else if (e.State == RecordingState.Idle)
                StatusMessage = StatusMessage is null ? "Ready" : StatusMessage;
        });
    }

    private void OnTrackWarning(object? sender, RecordingTrackWarningEventArgs e)
    {
        _logger.LogWarning("Track warning {Kind} for {Device}: {Msg}",
            e.Kind, e.Device.FriendlyName, e.Message);
        _ui.Post(() => ErrorMessage = e.Message);
    }

    private void OnDevicesChanged(object? sender, EventArgs e) => _ui.Post(() => _ = RefreshDevicesAsync(silent: true));

    private void OnSelectionListChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        StartRecordingCommand.NotifyCanExecuteChanged();
    }

    private void PersistSelections(IReadOnlyList<AudioDevice> audio, IReadOnlyList<VideoSource> video)
    {
        _settings.Current.SelectedAudioDeviceIds = audio.Select(a => a.Id).ToList();
        _settings.Current.SelectedVideoSourceIds = video.Select(v => v.Id).ToList();
        _settings.Save();
    }

    public async ValueTask DisposeAsync()
    {
        _elapsedTimer.Stop();
        _meter.LevelsChanged -= OnLevelsChanged;
        _orchestrator.StateChanged -= OnRecordingStateChanged;
        _orchestrator.TrackWarning -= OnTrackWarning;
        _devices.DevicesChanged -= OnDevicesChanged;
        _meter.Dispose();
        await _orchestrator.DisposeAsync().ConfigureAwait(false);
    }
}
