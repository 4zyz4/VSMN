using System.Collections.ObjectModel;

namespace VSMN.App.ViewModels;

/// <summary>One physical output device group shown on the left: all channels
/// of a local WASAPI endpoint or of a connected browser client.</summary>
public sealed class DeviceGroupViewModel : ViewModelBase
{
    public DeviceGroupViewModel(
        string kindLabel,
        bool isWeb,
        bool isAudioReady,
        string deviceId,
        string glyph,
        string title,
        string routeName,
        string subtitle,
        string tag,
        IEnumerable<ChannelCardViewModel> channels)
    {
        KindLabel = kindLabel;
        IsWeb = isWeb;
        IsAudioReady = isAudioReady;
        DeviceId = deviceId;
        Glyph = glyph;
        Title = title;
        RouteName = routeName;
        Subtitle = subtitle;
        Tag = tag;
        Channels = new ObservableCollection<ChannelCardViewModel>(channels);
    }

    public string KindLabel { get; }
    public bool IsWeb { get; }
    public bool IsAudioReady { get; }
    public string DeviceId { get; }
    public string Glyph { get; }
    public string Title { get; }

    /// <summary>Compact device name used in route summaries and stage nodes.</summary>
    public string RouteName { get; }
    public string Subtitle { get; }
    public string Tag { get; }
    public ObservableCollection<ChannelCardViewModel> Channels { get; }
    public int ChannelCount => Channels.Count;
}
