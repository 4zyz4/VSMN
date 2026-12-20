using VSMN.Core.Audio;

namespace VSMN.Core.Tests;

public class ChannelLayoutsTests
{
    [Fact]
    public void VirtualLayouts_HaveExpectedChannelCountsAndRoles()
    {
        Assert.Equal(2, ChannelLayouts.Stereo.ChannelCount);
        Assert.Equal(4, ChannelLayouts.Quad.ChannelCount);
        Assert.Equal(6, ChannelLayouts.Surround51.ChannelCount);
        Assert.Equal(8, ChannelLayouts.Surround71.ChannelCount);

        Assert.Equal([SpeakerRole.FrontLeft, SpeakerRole.FrontRight], ChannelLayouts.Stereo.Channels.Select(c => c.Role));
        Assert.Equal([SpeakerRole.FrontLeft, SpeakerRole.FrontRight, SpeakerRole.BackLeft, SpeakerRole.BackRight],
            ChannelLayouts.Quad.Channels.Select(c => c.Role));
        Assert.Equal(
            [SpeakerRole.FrontLeft, SpeakerRole.FrontRight, SpeakerRole.Center, SpeakerRole.Lfe, SpeakerRole.BackLeft, SpeakerRole.BackRight],
            ChannelLayouts.Surround51.Channels.Select(c => c.Role));
        Assert.Equal(
            [SpeakerRole.FrontLeft, SpeakerRole.FrontRight, SpeakerRole.Center, SpeakerRole.Lfe, SpeakerRole.BackLeft, SpeakerRole.BackRight, SpeakerRole.SideLeft, SpeakerRole.SideRight],
            ChannelLayouts.Surround71.Channels.Select(c => c.Role));
    }

    [Fact]
    public void Quad_ChannelsSitInFourCorners()
    {
        var quad = ChannelLayouts.Quad;
        Assert.Equal((-1.0, -0.86), (quad.Channels[0].StageX, quad.Channels[0].StageY));
        Assert.Equal((1.0, -0.86), (quad.Channels[1].StageX, quad.Channels[1].StageY));
        Assert.Equal((-1.0, 0.85), (quad.Channels[2].StageX, quad.Channels[2].StageY));
        Assert.Equal((1.0, 0.85), (quad.Channels[3].StageX, quad.Channels[3].StageY));
    }

    [Fact]
    public void UsbChannelConfigs_AreStandardMasks()
    {
        Assert.Equal(0x0003, ChannelLayouts.Stereo.UsbChannelConfig);
        Assert.Equal(0x0033, ChannelLayouts.Quad.UsbChannelConfig);
        Assert.Equal(0x003F, ChannelLayouts.Surround51.UsbChannelConfig);
        Assert.Equal(0x063F, ChannelLayouts.Surround71.UsbChannelConfig);
        Assert.Equal(0x063F, ChannelLayouts.Surround71.UsbChannelConfig & 0xFFFF);
        Assert.All(ChannelLayouts.VirtualLayouts, l => Assert.Equal(l.ChannelCount, l.GkmdRoles.Count));
    }

    [Theory]
    [InlineData("2.0", 44100, true)]
    [InlineData("2.0", 48000, true)]
    [InlineData("2.0", 96000, true)]
    [InlineData("4.0", 44100, true)]
    [InlineData("4.0", 48000, true)]
    [InlineData("4.0", 96000, true)]
    [InlineData("5.1", 44100, true)]
    [InlineData("5.1", 48000, true)]
    [InlineData("5.1", 96000, false)]
    [InlineData("7.1", 44100, true)]
    [InlineData("7.1", 48000, true)]
    [InlineData("7.1", 96000, false)]
    public void SupportedCombinations_FollowTheUac1PacketBudget(string layoutId, int rate, bool expected)
    {
        var layout = ChannelLayouts.Get(layoutId);
        Assert.Equal(expected, ChannelLayouts.IsSupported(layout, rate));
        if (expected) Assert.True(ChannelLayouts.MaxPacketBytes(layout, rate) <= ChannelLayouts.MaxIsoPacketBytes);
        else Assert.True(ChannelLayouts.MaxPacketBytes(layout, rate) > ChannelLayouts.MaxIsoPacketBytes);
    }

    [Fact]
    public void SupportedLayouts_At96k_AreOnlyStereoAndQuad()
    {
        Assert.Equal(["2.0", "4.0"], ChannelLayouts.SupportedLayouts(96000).Select(l => l.Id));
        Assert.Equal(["2.0", "4.0", "5.1", "7.1"], ChannelLayouts.SupportedLayouts(48000).Select(l => l.Id));
    }

    [Fact]
    public void UnknownLayout_FallsBackToQuad()
    {
        Assert.Same(ChannelLayouts.Quad, ChannelLayouts.Get("unknown"));
        Assert.Same(ChannelLayouts.Quad, ChannelLayouts.Get(null));
        Assert.Same(ChannelLayouts.Surround51, ChannelLayouts.Get("5.1"));
    }

    [Fact]
    public void WebChannelLayouts_ExposeOneTwoOrFourChannels()
    {
        Assert.Equal(["M"], ChannelLayouts.ForWebChannels(1).Select(c => c.Code));
        Assert.Equal(["L", "R"], ChannelLayouts.ForWebChannels(2).Select(c => c.Code));
        Assert.Equal(["FL", "FR", "RL", "RR"], ChannelLayouts.ForWebChannels(4).Select(c => c.Code));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChannelLayouts.ForWebChannels(3));
        Assert.True(ChannelLayouts.IsValidWebChannelCount(1));
        Assert.True(ChannelLayouts.IsValidWebChannelCount(2));
        Assert.True(ChannelLayouts.IsValidWebChannelCount(4));
        Assert.False(ChannelLayouts.IsValidWebChannelCount(3));
    }

    [Fact]
    public void EndpointChannels_UseWindowsSpeakerMaskOrder()
    {
        var surround = ChannelLayouts.ForEndpoint(6, 0x3F);
        Assert.Equal(["FL", "FR", "FC", "LFE", "BL", "BR"], surround.Select(c => c.Code));

        var sevenOne = ChannelLayouts.ForEndpoint(8, 0x63F);
        Assert.Equal(["FL", "FR", "FC", "LFE", "BL", "BR", "SL", "SR"], sevenOne.Select(c => c.Code));
        Assert.Equal(Enumerable.Range(0, 8), sevenOne.Select(c => c.Index));
    }

    [Fact]
    public void EndpointChannels_HandleStereoMonoAndUnknownMasks()
    {
        Assert.Equal(["L", "R"], ChannelLayouts.ForEndpoint(2, 0).Select(c => c.Code));
        Assert.Equal(["FL", "FR"], ChannelLayouts.ForEndpoint(2, 0x3).Select(c => c.Code));
        Assert.Equal(["M"], ChannelLayouts.ForEndpoint(1, 0x4).Select(c => c.Code));

        // Only two bits known but four channels requested: fill the rest with CHn.
        var padded = ChannelLayouts.ForEndpoint(4, 0x3);
        Assert.Equal(["FL", "FR", "CH3", "CH4"], padded.Select(c => c.Code));
        Assert.Equal(SpeakerRole.Unknown, padded[3].Role);
    }
}
