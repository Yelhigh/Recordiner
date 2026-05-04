using CommunityToolkit.Mvvm.ComponentModel;
using Recordiner.Core.Enums;
using Recordiner.Core.Models;

namespace Recordiner.Presentation.ViewModels;

public sealed partial class VideoSourceViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    public VideoSourceViewModel(VideoSource source)
    {
        Source = source;
    }

    public VideoSource Source { get; }

    public string Id => Source.Id;

    public string FriendlyName => Source.FriendlyName;

    public VideoSourceKind Kind => Source.Kind;

    public string KindLabel => Source.Kind == VideoSourceKind.Display ? "Display" : "Window";

    public string SizeLabel => Source.Width > 0 && Source.Height > 0
        ? $"{Source.Width} × {Source.Height}"
        : string.Empty;

    public bool IsPrimary => Source.IsPrimary;
}
