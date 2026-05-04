using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordiner.Core.Abstractions;
using Recordiner.Core.Enums;
using CoreVideoEncoder = Recordiner.Core.Enums.VideoEncoder;

namespace Recordiner.Presentation.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;

    public SettingsViewModel(ISettingsService settings)
    {
        _settings = settings;
        var s = settings.Current;
        _outputFolder = s.OutputFolder;
        _videoQuality = s.VideoQuality;
        _videoEncoder = s.VideoEncoder;
        _frameRate = s.FrameRate;
        _captureCursor = s.CaptureCursor;
        _highlightMouseClicks = s.HighlightMouseClicks;
        _useSessionFolders = s.UseSessionFolders;
        _globalHotkey = s.GlobalHotkey ?? string.Empty;
    }

    public IReadOnlyList<VideoQualityPreset> QualityPresets { get; } = Enum.GetValues<VideoQualityPreset>();

    public IReadOnlyList<CoreVideoEncoder> Encoders { get; } = Enum.GetValues<CoreVideoEncoder>();

    public IReadOnlyList<int> FrameRates { get; } = new[] { 24, 30, 60, 120 };

    [ObservableProperty]
    private string _outputFolder;

    [ObservableProperty]
    private VideoQualityPreset _videoQuality;

    [ObservableProperty]
    private CoreVideoEncoder _videoEncoder;

    [ObservableProperty]
    private int _frameRate;

    [ObservableProperty]
    private bool _captureCursor;

    [ObservableProperty]
    private bool _highlightMouseClicks;

    [ObservableProperty]
    private bool _useSessionFolders;

    [ObservableProperty]
    private string _globalHotkey;

    [RelayCommand]
    private void Save()
    {
        var s = _settings.Current;
        s.OutputFolder = OutputFolder;
        s.VideoQuality = VideoQuality;
        s.VideoEncoder = VideoEncoder;
        s.FrameRate = FrameRate;
        s.CaptureCursor = CaptureCursor;
        s.HighlightMouseClicks = HighlightMouseClicks;
        s.UseSessionFolders = UseSessionFolders;
        s.GlobalHotkey = string.IsNullOrWhiteSpace(GlobalHotkey) ? null : GlobalHotkey;
        _settings.Save();
    }

    [RelayCommand]
    private void OpenOutputFolder()
    {
        try
        {
            if (!Directory.Exists(OutputFolder)) Directory.CreateDirectory(OutputFolder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = OutputFolder,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }
}
