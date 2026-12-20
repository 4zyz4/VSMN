using System.Collections.ObjectModel;

namespace VSMN.Core.Audio;

/// <summary>A virtual surround layout exposed to Windows through GKMD's UAC1
/// audio device. UsbChannelConfig is written to wChannelConfig; GkmdRoles are
/// the semantic channel roles passed to GKProfileBuilder.AudioOutput.</summary>
public sealed class ChannelLayout
{
    public ChannelLayout(
        string id,
        string name,
        string shortName,
        string description,
        ushort usbChannelConfig,
        IReadOnlyList<ChannelDefinition> channels,
        IReadOnlyList<string> gkmdRoles)
    {
        Id = id;
        Name = name;
        ShortName = shortName;
        Description = description;
        UsbChannelConfig = usbChannelConfig;
        Channels = channels;
        GkmdRoles = gkmdRoles;
    }

    public string Id { get; }
    public string Name { get; }
    public string ShortName { get; }
    public string Description { get; }
    public ushort UsbChannelConfig { get; }
    public IReadOnlyList<ChannelDefinition> Channels { get; }
    public IReadOnlyList<string> GkmdRoles { get; }
    public int ChannelCount => Channels.Count;

    public ChannelDefinition? FindChannel(int index) =>
        index >= 0 && index < Channels.Count ? Channels[index] : null;

    public int IndexOfRole(SpeakerRole role)
    {
        for (var i = 0; i < Channels.Count; i++)
            if (Channels[i].Role == role) return i;
        return -1;
    }
}

/// <summary>Channel layouts, sample-rate choices and UAC1 packet-limit rules.</summary>
public static class ChannelLayouts
{
    public const string Layout20 = "2.0";
    public const string Layout40 = "4.0";
    public const string Layout51 = "5.1";
    public const string Layout71 = "7.1";

    public const int BitsPerSample = 16;
    public const int MaxIsoPacketBytes = 1023;

    public static readonly int[] SampleRates = [44100, 48000, 96000];

    public static readonly ChannelLayout Stereo = new(
        Layout20,
        "2.0 立体声",
        "STEREO",
        "前置左 / 前置右",
        0x0003,
        [
            new ChannelDefinition(0, "FL", "前置左", "FRONT L", SpeakerRole.FrontLeft, -1.0, -0.78),
            new ChannelDefinition(1, "FR", "前置右", "FRONT R", SpeakerRole.FrontRight, 1.0, -0.78),
        ],
        ["speakerLeft", "speakerRight"]);

    public static readonly ChannelLayout Quad = new(
        Layout40,
        "4.0 四声道",
        "QUAD",
        "四个角落：前置左 / 前置右 / 后置左 / 后置右",
        0x0033,
        [
            new ChannelDefinition(0, "FL", "前置左", "FRONT L", SpeakerRole.FrontLeft, -1.0, -0.86),
            new ChannelDefinition(1, "FR", "前置右", "FRONT R", SpeakerRole.FrontRight, 1.0, -0.86),
            new ChannelDefinition(2, "BL", "后置左", "REAR L", SpeakerRole.BackLeft, -1.0, 0.85),
            new ChannelDefinition(3, "BR", "后置右", "REAR R", SpeakerRole.BackRight, 1.0, 0.85),
        ],
        ["speakerLeft", "speakerRight", "speakerBackLeft", "speakerBackRight"]);

    public static readonly ChannelLayout Surround51 = new(
        Layout51,
        "5.1 环绕声",
        "5.1 SURROUND",
        "前置左 / 前置右 / 中置 / 低音炮 / 后置左 / 后置右",
        0x003F,
        [
            new ChannelDefinition(0, "FL", "前置左", "FRONT L", SpeakerRole.FrontLeft, -1.0, -0.86),
            new ChannelDefinition(1, "FR", "前置右", "FRONT R", SpeakerRole.FrontRight, 1.0, -0.86),
            new ChannelDefinition(2, "C", "中置", "CENTER", SpeakerRole.Center, 0.0, -0.95),
            new ChannelDefinition(3, "LFE", "低音炮", "LOW FREQ", SpeakerRole.Lfe, 0.0, 0.30),
            new ChannelDefinition(4, "BL", "后置左", "REAR L", SpeakerRole.BackLeft, -1.0, 0.85),
            new ChannelDefinition(5, "BR", "后置右", "REAR R", SpeakerRole.BackRight, 1.0, 0.85),
        ],
        ["speakerLeft", "speakerRight", "speakerCenter", "speakerLfe", "speakerBackLeft", "speakerBackRight"]);

    public static readonly ChannelLayout Surround71 = new(
        Layout71,
        "7.1 环绕声",
        "7.1 SURROUND",
        "前置左 / 前置右 / 中置 / 低音炮 / 后置左 / 后置右 / 侧置左 / 侧置右",
        0x063F,
        [
            new ChannelDefinition(0, "FL", "前置左", "FRONT L", SpeakerRole.FrontLeft, -1.0, -0.86),
            new ChannelDefinition(1, "FR", "前置右", "FRONT R", SpeakerRole.FrontRight, 1.0, -0.86),
            new ChannelDefinition(2, "C", "中置", "CENTER", SpeakerRole.Center, 0.0, -0.95),
            new ChannelDefinition(3, "LFE", "低音炮", "LOW FREQ", SpeakerRole.Lfe, 0.0, 0.30),
            new ChannelDefinition(4, "BL", "后置左", "REAR L", SpeakerRole.BackLeft, -1.0, 0.85),
            new ChannelDefinition(5, "BR", "后置右", "REAR R", SpeakerRole.BackRight, 1.0, 0.85),
            new ChannelDefinition(6, "SL", "侧置左", "SIDE L", SpeakerRole.SideLeft, -1.0, 0.05),
            new ChannelDefinition(7, "SR", "侧置右", "SIDE R", SpeakerRole.SideRight, 1.0, 0.05),
        ],
        ["speakerLeft", "speakerRight", "speakerCenter", "speakerLfe", "speakerBackLeft", "speakerBackRight", "speakerSideLeft", "speakerSideRight"]);

    public static readonly IReadOnlyList<ChannelLayout> VirtualLayouts = [Stereo, Quad, Surround51, Surround71];

    public static ChannelLayout Get(string? id)
    {
        foreach (var layout in VirtualLayouts)
            if (string.Equals(layout.Id, id, StringComparison.OrdinalIgnoreCase))
                return layout;
        return Quad;
    }

    public static bool IsKnownSampleRate(int sampleRate) => Array.IndexOf(SampleRates, sampleRate) >= 0;

    public static string SampleRateLabel(int sampleRate) => sampleRate switch
    {
        44100 => "44.1 kHz",
        48000 => "48 kHz",
        96000 => "96 kHz",
        _ => $"{sampleRate} Hz",
    };

    public static string SampleRateLongLabel(int sampleRate) => sampleRate switch
    {
        44100 => "44,100 Hz",
        48000 => "48,000 Hz",
        96000 => "96,000 Hz",
        _ => $"{sampleRate:N0} Hz",
    };

    /// <summary>Reproduces GKMD's UAC1 high-speed limit: one extra frame of
    /// headroom per 1 ms isochronous packet, 16-bit little-endian PCM, and
    /// the 1023-byte USB 2.0 high-speed isochronous transaction cap.</summary>
    public static int MaxPacketBytes(ChannelLayout layout, int sampleRate)
    {
        var framesPerMs = (sampleRate + 999) / 1000;
        return (framesPerMs + 1) * layout.ChannelCount * (BitsPerSample / 8);
    }

    public static bool IsSupported(ChannelLayout layout, int sampleRate) =>
        sampleRate > 0 && IsKnownSampleRate(sampleRate) && MaxPacketBytes(layout, sampleRate) <= MaxIsoPacketBytes;

    /// <summary>Layouts that fit in one 1023-byte isochronous packet at the
    /// given sample rate. 96 kHz only fits 2.0 and 4.0.</summary>
    public static IReadOnlyList<ChannelLayout> SupportedLayouts(int sampleRate)
    {
        var list = new List<ChannelLayout>(4);
        foreach (var layout in VirtualLayouts)
            if (IsSupported(layout, sampleRate)) list.Add(layout);
        return list;
    }

    /// <summary>Channel list for a browser / phone output device.</summary>
    public static IReadOnlyList<ChannelDefinition> ForWebChannels(int channels) => channels switch
    {
        1 =>
        [
            new ChannelDefinition(0, "M", "单声道", "MONO", SpeakerRole.Mono),
        ],
        2 =>
        [
            new ChannelDefinition(0, "L", "左", "LEFT", SpeakerRole.FrontLeft),
            new ChannelDefinition(1, "R", "右", "RIGHT", SpeakerRole.FrontRight),
        ],
        4 =>
        [
            new ChannelDefinition(0, "FL", "前置左", "FRONT L", SpeakerRole.FrontLeft),
            new ChannelDefinition(1, "FR", "前置右", "FRONT R", SpeakerRole.FrontRight),
            new ChannelDefinition(2, "RL", "后置左", "REAR L", SpeakerRole.BackLeft),
            new ChannelDefinition(3, "RR", "后置右", "REAR R", SpeakerRole.BackRight),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(channels), channels, "Web clients expose 1, 2 or 4 channels."),
    };

    public static bool IsValidWebChannelCount(int channels) => channels is 1 or 2 or 4;

    private static readonly (int Bit, string Code, string Name, string English, SpeakerRole Role)[] WindowsSpeakerBits =
    [
        (0, "FL", "前置左", "FRONT L", SpeakerRole.FrontLeft),
        (1, "FR", "前置右", "FRONT R", SpeakerRole.FrontRight),
        (2, "FC", "中置", "CENTER", SpeakerRole.Center),
        (3, "LFE", "低音炮", "LOW FREQ", SpeakerRole.Lfe),
        (4, "BL", "后置左", "REAR L", SpeakerRole.BackLeft),
        (5, "BR", "后置右", "REAR R", SpeakerRole.BackRight),
        (6, "FLC", "前中左", "FRONT L CTR", SpeakerRole.FrontLeftOfCenter),
        (7, "FRC", "前中右", "FRONT R CTR", SpeakerRole.FrontRightOfCenter),
        (8, "BC", "后中", "REAR CTR", SpeakerRole.BackCenter),
        (9, "SL", "侧置左", "SIDE L", SpeakerRole.SideLeft),
        (10, "SR", "侧置右", "SIDE R", SpeakerRole.SideRight),
        (11, "TC", "顶中", "TOP CTR", SpeakerRole.TopCenter),
        (12, "TFL", "顶前左", "TOP FRONT L", SpeakerRole.TopFrontLeft),
        (13, "TFC", "顶前中", "TOP FRONT CTR", SpeakerRole.TopFrontCenter),
        (14, "TFR", "顶前右", "TOP FRONT R", SpeakerRole.TopFrontRight),
        (15, "TBL", "顶后左", "TOP REAR L", SpeakerRole.TopBackLeft),
        (16, "TBC", "顶后中", "TOP REAR CTR", SpeakerRole.TopBackCenter),
        (17, "TBR", "顶后右", "TOP REAR R", SpeakerRole.TopBackRight),
    ];

    /// <summary>Build channel definitions for a local WASAPI endpoint from its
    /// channel count and WAVEFORMATEXTENSIBLE channel mask.</summary>
    public static IReadOnlyList<ChannelDefinition> ForEndpoint(int channels, uint channelMask)
    {
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        var result = new List<ChannelDefinition>(channels);

        if (channels == 1)
        {
            result.Add(new ChannelDefinition(0, "M", "单声道", "MONO", SpeakerRole.Mono));
            return result;
        }

        if (channelMask != 0)
        {
            foreach (var entry in WindowsSpeakerBits)
            {
                if (result.Count >= channels) break;
                if ((channelMask & (1u << entry.Bit)) == 0) continue;
                result.Add(new ChannelDefinition(result.Count, entry.Code, entry.Name, entry.English, entry.Role));
            }
        }

        if (result.Count == 0 && channels == 2)
        {
            // Plain WAVEFORMATEX or an empty mask: the Windows convention for
            // a stereo endpoint is left then right.
            result.Add(new ChannelDefinition(0, "L", "左", "LEFT", SpeakerRole.FrontLeft));
            result.Add(new ChannelDefinition(1, "R", "右", "RIGHT", SpeakerRole.FrontRight));
            return result;
        }

        for (var i = result.Count; i < channels; i++)
            result.Add(new ChannelDefinition(i, $"CH{i + 1}", $"声道 {i + 1}", $"CHANNEL {i + 1}", SpeakerRole.Unknown));

        return new ReadOnlyCollection<ChannelDefinition>(result);
    }
}
