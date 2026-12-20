using VSMN.Core.Audio;

namespace VSMN.App.Services;

/// <summary>Immutable description of one active local WASAPI render endpoint.
/// COM device objects are never kept here; a fresh MMDevice is opened for each
/// playback sink.</summary>
public sealed class LocalAudioDevice
{
    public LocalAudioDevice(
        string id,
        string name,
        string adapterName,
        string shortName,
        int channels,
        int sampleRate,
        int bitsPerSample,
        string formatLabel,
        IReadOnlyList<ChannelDefinition> channelDefinitions)
    {
        Id = id;
        Name = name;
        AdapterName = adapterName;
        ShortName = shortName;
        Channels = channels;
        SampleRate = sampleRate;
        BitsPerSample = bitsPerSample;
        FormatLabel = formatLabel;
        ChannelDefinitions = channelDefinitions;
    }

    public string Id { get; }
    public string Name { get; }
    public string AdapterName { get; }
    public string ShortName { get; }
    public int Channels { get; }
    public int SampleRate { get; }
    public int BitsPerSample { get; }
    public string FormatLabel { get; }
    public IReadOnlyList<ChannelDefinition> ChannelDefinitions { get; }

    public string Signature => $"{Id}|{Name}|{AdapterName}|{Channels}|{SampleRate}|{BitsPerSample}";
}
