using CommunityToolkit.Mvvm.ComponentModel;
using Recordiner.Core.Enums;
using Recordiner.Core.Models;

namespace Recordiner.Presentation.ViewModels;

public sealed partial class AudioDeviceViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private float _peak;

    public AudioDeviceViewModel(AudioDevice device)
    {
        Device = device;
    }

    public AudioDevice Device { get; }

    public string Id => Device.Id;

    public string FriendlyName => Device.FriendlyName;

    public bool IsDefault => Device.IsDefault;

    public AudioDeviceKind Kind => Device.Kind;

    public string KindLabel => Device.Kind == AudioDeviceKind.Render ? "Output (loopback)" : "Microphone";
}
