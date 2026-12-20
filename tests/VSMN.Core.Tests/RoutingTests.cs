using VSMN.Core.Audio;
using VSMN.Core.Routing;

namespace VSMN.Core.Tests;

public class RoutingTests
{
    private static AudioRoute Route(int virtualChannel, DestinationKind kind, string device, int destinationChannel) =>
        new() { VirtualChannel = virtualChannel, Kind = kind, DeviceId = device, DestinationChannel = destinationChannel };

    [Fact]
    public void Assign_ReplacesDestinationOfSameVirtualChannel()
    {
        var table = new RouteTable();
        var changes = 0;
        table.Changed += () => changes++;

        Assert.True(table.Assign(Route(0, DestinationKind.Local, "dev-a", 0)));
        Assert.True(table.Assign(Route(0, DestinationKind.Web, "client-1", 1)));
        Assert.False(table.Assign(Route(0, DestinationKind.Web, "client-1", 1)));

        var snapshot = table.Snapshot();
        Assert.Single(snapshot);
        Assert.Equal(DestinationKind.Web, snapshot[0].Kind);
        Assert.Equal("client-1", snapshot[0].DeviceId);
        Assert.Equal(1, snapshot[0].DestinationChannel);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void SeveralVirtualChannels_MayTargetTheSamePhysicalChannel()
    {
        var table = new RouteTable();
        table.Assign(Route(0, DestinationKind.Local, "dev", 0));
        table.Assign(Route(1, DestinationKind.Local, "dev", 0));
        Assert.Equal(2, table.Count);
        Assert.Equal([0, 1], table.Snapshot().Select(r => r.VirtualChannel));
    }

    [Fact]
    public void RemoveAndPrune_WorkOnVirtualAndDestinationChannels()
    {
        var table = new RouteTable();
        table.Assign(Route(0, DestinationKind.Local, "local-1", 0));
        table.Assign(Route(1, DestinationKind.Local, "local-1", 1));
        table.Assign(Route(2, DestinationKind.Web, "web-1", 0));
        table.Assign(Route(3, DestinationKind.Web, "web-1", 3));
        table.Assign(Route(7, DestinationKind.Web, "web-1", 1));

        var changes = 0;
        table.Changed += () => changes++;

        Assert.True(table.PruneDestination(DestinationKind.Web, "web-1", 2));
        Assert.Equal([0, 1, 2, 7], table.Snapshot().Select(r => r.VirtualChannel));
        Assert.Equal(1, changes);
        changes = 0;

        Assert.True(table.PruneVirtualChannels(6));
        Assert.Equal([0, 1, 2], table.Snapshot().Select(r => r.VirtualChannel));
        Assert.Equal(1, changes);

        Assert.True(table.RemoveVirtualChannel(1));
        Assert.False(table.RemoveVirtualChannel(1));
        Assert.Equal([0, 2], table.Snapshot().Select(r => r.VirtualChannel));

        Assert.True(table.RemoveDestination(DestinationKind.Local, "local-1"));
        Assert.Equal([2], table.Snapshot().Select(r => r.VirtualChannel));

        Assert.True(table.Clear());
        Assert.False(table.Clear());
        Assert.Empty(table.Snapshot());
    }

    [Fact]
    public void Assign_ValidatesIndicesAndDevice()
    {
        var table = new RouteTable();
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Assign(Route(-1, DestinationKind.Local, "dev", 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Assign(Route(0, DestinationKind.Local, "dev", -1)));
        Assert.Throws<ArgumentException>(() => table.Assign(Route(0, DestinationKind.Local, " ", 0)));
    }

    [Fact]
    public void ReplaceAll_KeepsOneRoutePerVirtualChannelAndSkipsInvalidRows()
    {
        var table = new RouteTable();
        table.ReplaceAll(
        [
            Route(0, DestinationKind.Local, "a", 0),
            Route(0, DestinationKind.Web, "b", 1), // wins
            Route(-1, DestinationKind.Local, "a", 0),
            Route(1, DestinationKind.Local, "", 0),
            Route(2, DestinationKind.Local, "a", -1),
            Route(3, DestinationKind.Web, "c", 2),
        ]);

        var snapshot = table.Snapshot();
        Assert.Equal([0, 3], snapshot.Select(r => r.VirtualChannel));
        Assert.Equal("b", snapshot[0].DeviceId);
        Assert.Equal("c", snapshot[1].DeviceId);
    }

    [Fact]
    public void KeyOf_DistinguishesLocalAndWebDevicesWithTheSameId()
    {
        Assert.Equal("local:abc", RouteTable.KeyOf(DestinationKind.Local, "abc"));
        Assert.Equal("web:abc", RouteTable.KeyOf(DestinationKind.Web, "abc"));
    }

    [Fact]
    public void Remap_4To51_MovesRearChannelsToTheirNewIndices()
    {
        var routes = new[]
        {
            Route(0, DestinationKind.Local, "a", 0), // front left
            Route(1, DestinationKind.Local, "a", 1), // front right
            Route(2, DestinationKind.Web, "web", 0), // rear left
            Route(3, DestinationKind.Web, "web", 1), // rear right
        };

        var remapped = RouteRemapper.Remap(ChannelLayouts.Quad, ChannelLayouts.Surround51, routes);
        Assert.Equal([0, 1, 4, 5], remapped.Select(r => r.VirtualChannel));
        Assert.Equal("web", remapped[2].DeviceId);
        Assert.Equal(0, remapped[2].DestinationChannel);
        Assert.Equal(1, remapped[3].DestinationChannel);
    }

    [Fact]
    public void Remap_51To40_DropsCenterAndLfeAndMovesRears()
    {
        var routes = new[]
        {
            Route(0, DestinationKind.Local, "a", 0),
            Route(2, DestinationKind.Local, "a", 0), // center -> dropped
            Route(3, DestinationKind.Local, "a", 1), // lfe -> dropped
            Route(4, DestinationKind.Web, "web", 0), // back left -> 2
            Route(5, DestinationKind.Web, "web", 1), // back right -> 3
        };

        var remapped = RouteRemapper.Remap(ChannelLayouts.Surround51, ChannelLayouts.Quad, routes);
        Assert.Equal([0, 2, 3], remapped.Select(r => r.VirtualChannel));
        Assert.Equal([0, 0, 1], remapped.Select(r => r.DestinationChannel));
    }

    [Fact]
    public void Remap_71To51_DropsSidesAndKeepsAllMainChannels()
    {
        var routes = Enumerable.Range(0, 8)
            .Select(i => Route(i, DestinationKind.Local, "dev", i % 2))
            .ToArray();

        var remapped = RouteRemapper.Remap(ChannelLayouts.Surround71, ChannelLayouts.Surround51, routes);
        Assert.Equal([0, 1, 2, 3, 4, 5], remapped.Select(r => r.VirtualChannel));
    }

    [Fact]
    public void Remap_ToStereo_KeepsOnlyFrontLeftAndRight()
    {
        var routes = Enumerable.Range(0, 6).Select(i => Route(i, DestinationKind.Web, "web", 0)).ToArray();
        var remapped = RouteRemapper.Remap(ChannelLayouts.Surround51, ChannelLayouts.Stereo, routes);
        Assert.Equal([0, 1], remapped.Select(r => r.VirtualChannel));
    }

    [Fact]
    public void MixRoutesInto_MapsChannelsAndMixesWithoutTouchingUnroutedChannels()
    {
        // 4 virtual channels, 3 frames. Virtual L = 0.25, virtual R = 0.5.
        float[] input =
        [
            0.25f, 0.50f, 0f, 0f,
            0.20f, 0.40f, 0f, 0f,
            0.10f, 0.30f, 0f, 0f,
        ];
        var routes = new[]
        {
            Route(0, DestinationKind.Local, "dev", 0), // L -> dest 0
            Route(1, DestinationKind.Local, "dev", 0), // R -> dest 0 (mixed)
            Route(1, DestinationKind.Local, "dev", 2), // R -> dest 2
        };
        var destination = new float[3 * 4];

        RouteMixer.MixRoutesInto(input, virtualChannels: 4, frameCount: 3, destinationChannels: 4, routes, destination);

        // dest 0 = L + R, dest 1 untouched, dest 2 = R, dest 3 untouched.
        Assert.Equal(0.75f, destination[0], 4);
        Assert.Equal(0f, destination[1], 4);
        Assert.Equal(0.50f, destination[2], 4);
        Assert.Equal(0f, destination[3], 4);
        Assert.Equal(0.60f, destination[4], 4);
        Assert.Equal(0.40f, destination[6], 4);
        Assert.Equal(0.40f, destination[8], 4);
        Assert.Equal(0.30f, destination[10], 4);
    }

    [Fact]
    public void MixRoutesInto_ClampsAndIgnoresOutOfRangeRoutes()
    {
        float[] input = [0.8f, 0.3f, 0.8f, 0.3f];
        var routes = new[]
        {
            Route(0, DestinationKind.Local, "dev", 0),
            Route(1, DestinationKind.Local, "dev", 0),
            Route(0, DestinationKind.Local, "dev", 2),
            Route(9, DestinationKind.Local, "dev", 1),  // virtual channel out of range
            Route(0, DestinationKind.Local, "dev", 5),  // destination channel out of range
            Route(9, DestinationKind.Local, "dev", 5),  // both out of range
        };
        var destination = new float[2 * 3];

        RouteMixer.MixRoutesInto(input, virtualChannels: 2, frameCount: 2, destinationChannels: 3, routes, destination);

        Assert.Equal(1f, destination[0]); // 0.8 + 0.8 clamped
        Assert.Equal(0f, destination[1]);
        Assert.Equal(0.8f, destination[2]);
        Assert.Equal(1f, destination[3]);
        Assert.Equal(0f, destination[4]);
        Assert.Equal(0.8f, destination[5]);
    }

    [Fact]
    public void MixRoutesInto_AppliesPerDestinationChannelGainBeforeClamp()
    {
        float[] input = [0.8f, 0.4f, 0.8f, 0.2f];
        var routes = new[]
        {
            Route(0, DestinationKind.Web, "client", 0),
            Route(1, DestinationKind.Web, "client", 0), // mixed into dest 0
            Route(0, DestinationKind.Web, "client", 1),
            Route(1, DestinationKind.Web, "client", 2), // no gain entry -> 1.0
        };
        float[] gains = [0.5f, 0f, float.NaN];
        var destination = new float[2 * 3];

        RouteMixer.MixRoutesInto(input, virtualChannels: 2, frameCount: 2, destinationChannels: 3, routes, gains, destination);

        // dest 0 = (0.8 + 0.4) * 0.5 = 0.6, dest 1 muted, dest 2 falls back to unity gain.
        Assert.Equal(0.60f, destination[0], 4);
        Assert.Equal(0f, destination[1], 4);
        Assert.Equal(0.40f, destination[2], 4);
        Assert.Equal(0.50f, destination[3], 4);
        Assert.Equal(0f, destination[4], 4);
        Assert.Equal(0.20f, destination[5], 4);
    }

    [Fact]
    public void ChannelVolumeTable_DefaultsToUnityAndStoresCopyOnWriteGains()
    {
        var volumes = new ChannelVolumeTable();
        Assert.Equal(1f, volumes.Get(DestinationKind.Local, "speaker", 0));

        Assert.True(volumes.Set(DestinationKind.Local, "speaker", 1, 0.25f));
        Assert.False(volumes.Set(DestinationKind.Local, "speaker", 1, 0.25f));
        Assert.False(volumes.Set(DestinationKind.Local, "speaker", 0, 2f)); // clamped to 1: already default
        Assert.True(volumes.Set(DestinationKind.Web, "phone", 0, 0f));

        var localGains = volumes.GetGains(DestinationKind.Local, "speaker");
        Assert.Equal(1f, localGains[0]);
        Assert.Equal(0.25f, localGains[1]);
        Assert.Equal(1f, volumes.GetGains(DestinationKind.Local, "speaker")[2]);
        Assert.Equal(0f, volumes.Get(DestinationKind.Web, "phone", 0));

        // A second destination has an independent gain array.
        Assert.Equal(1f, volumes.Get(DestinationKind.Local, "other", 1));

        // Setting a channel back to 100% removes it from the persisted snapshot.
        Assert.True(volumes.Set(DestinationKind.Web, "phone", 0, 2f)); // clamped to 1 -> removes entry
        Assert.Equal(1f, volumes.Get(DestinationKind.Web, "phone", 0));
        Assert.DoesNotContain(volumes.GetGains(DestinationKind.Web, "phone"), g => g != 1f);
    }

    [Fact]
    public void ChannelVolumeTable_SnapshotAndReplaceAll_RoundTrip()
    {
        var volumes = new ChannelVolumeTable();
        volumes.Set(DestinationKind.Local, "speaker", 0, 0.5f);
        volumes.Set(DestinationKind.Local, "speaker", 1, 0f);
        volumes.Set(DestinationKind.Web, "client-1", 3, 0.75f);

        var snapshot = volumes.Snapshot();
        Assert.Equal(3, snapshot.Count);
        Assert.Equal(DestinationKind.Local, snapshot[0].Kind);
        Assert.Equal(0.5f, snapshot[0].Volume);
        Assert.Equal(0f, snapshot[1].Volume);
        Assert.Equal(DestinationKind.Web, snapshot[2].Kind);
        Assert.Equal("client-1", snapshot[2].DeviceId);
        Assert.Equal(3, snapshot[2].Channel);
        Assert.Equal(0.75f, snapshot[2].Volume);

        var restored = new ChannelVolumeTable();
        restored.ReplaceAll(snapshot);
        Assert.Equal(0.5f, restored.Get(DestinationKind.Local, "speaker", 0));
        Assert.Equal(0f, restored.Get(DestinationKind.Local, "speaker", 1));
        Assert.Equal(0.75f, restored.Get(DestinationKind.Web, "client-1", 3));
        Assert.Equal(1f, restored.Get(DestinationKind.Web, "client-1", 0));

        restored.ReplaceAll(null);
        Assert.Equal(1f, restored.Get(DestinationKind.Local, "speaker", 0));
        Assert.Empty(restored.Snapshot());
    }
}
