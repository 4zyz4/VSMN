using CommunityToolkit.Mvvm.ComponentModel;
using VSMN.Core.Models;
using VSMN.Core.Routing;

namespace VSMN.App.ViewModels;

/// <summary>One draggable channel card on the left. Its text payload is decoded
/// by the right-hand drop target to create an AudioRoute. Each card also owns
/// the output volume of that physical channel.</summary>
public sealed partial class ChannelCardViewModel : ViewModelBase
{
    private readonly Action<ChannelCardViewModel, double>? _onVolumeChanged;
    private bool _updatingVolumeFromDevice;

    public ChannelCardViewModel(
        DestinationKind kind,
        string deviceId,
        string deviceTitle,
        int channelIndex,
        string code,
        string name,
        string englishName,
        double volumePercent = 100,
        Action<ChannelCardViewModel, double>? onVolumeChanged = null)
    {
        Kind = kind;
        DeviceId = deviceId;
        DeviceTitle = deviceTitle;
        ChannelIndex = channelIndex;
        Code = code;
        Name = name;
        EnglishName = englishName;
        _onVolumeChanged = onVolumeChanged;
        VolumePercent = Math.Clamp(volumePercent, 0, 100);
    }

    public DestinationKind Kind { get; }
    public string DeviceId { get; }
    public string DeviceTitle { get; }
    public int ChannelIndex { get; }
    public string Code { get; }
    public string Name { get; }
    public string EnglishName { get; }

    public string DragPayload => ChannelDragPayload.Encode(Kind, DeviceId, ChannelIndex);

    [ObservableProperty]
    public partial bool IsMapped { get; set; }

    /// <summary>"未映射" or e.g. "← FL 前置左".</summary>
    [ObservableProperty]
    public partial string UsageText { get; set; } = "未映射";

    /// <summary>Output volume of this physical channel in percent (0..100).</summary>
    [ObservableProperty]
    public partial double VolumePercent { get; set; } = 100;

    public string VolumeText => Math.Round(VolumePercent).ToString("0") + "%";

    public string VolumeToolTip => Kind == DestinationKind.Local
        ? "直接调整该声道对应的 Windows 输出设备音量"
        : "调整该声道输出音量";

    /// <summary>Refreshes the slider from the actual Windows endpoint volume
    /// without feeding the change back into the audio layer.</summary>
    public void UpdateVolumeFromDevice(double percent)
    {
        var clamped = Math.Clamp(Math.Round(percent), 0, 100);
        if (Math.Abs(Math.Round(VolumePercent) - clamped) < 0.0001) return;
        _updatingVolumeFromDevice = true;
        try
        {
            VolumePercent = clamped;
        }
        finally
        {
            _updatingVolumeFromDevice = false;
        }
    }

    partial void OnVolumePercentChanged(double value)
    {
        var clamped = Math.Clamp(Math.Round(value), 0, 100);
        if (Math.Abs(clamped - value) > 0.0001)
        {
            VolumePercent = clamped;
            return;
        }
        OnPropertyChanged(nameof(VolumeText));
        if (_updatingVolumeFromDevice) return;
        _onVolumeChanged?.Invoke(this, clamped);
    }

    public bool Matches(DestinationKind kind, string deviceId, int channelIndex) =>
        Kind == kind && DeviceId == deviceId && ChannelIndex == channelIndex;
}
