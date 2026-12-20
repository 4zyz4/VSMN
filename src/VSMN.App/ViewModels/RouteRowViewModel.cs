using CommunityToolkit.Mvvm.Input;

namespace VSMN.App.ViewModels;

/// <summary>One line in the routing table below the virtual stage.</summary>
public sealed partial class RouteRowViewModel : ViewModelBase
{
    private readonly Action<int> _onRemove;

    public RouteRowViewModel(
        int virtualChannelIndex,
        string virtualCode,
        string virtualName,
        string destinationTitle,
        string destinationChannel,
        string fullDescription,
        Action<int> onRemove)
    {
        VirtualChannelIndex = virtualChannelIndex;
        VirtualCode = virtualCode;
        VirtualName = virtualName;
        DestinationTitle = destinationTitle;
        DestinationChannel = destinationChannel;
        FullDescription = fullDescription;
        _onRemove = onRemove;
    }

    public int VirtualChannelIndex { get; }
    public string VirtualCode { get; }
    public string VirtualName { get; }
    public string DestinationTitle { get; }
    public string DestinationChannel { get; }
    public string FullDescription { get; }

    [RelayCommand]
    private void Remove() => _onRemove(VirtualChannelIndex);
}
