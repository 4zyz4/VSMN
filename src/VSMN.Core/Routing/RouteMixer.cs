namespace VSMN.Core.Routing;

/// <summary>Mixes virtual channels into one destination bus.</summary>
public static class RouteMixer
{
    /// <summary>Zero <paramref name="destination"/> and accumulate the supplied
    /// routes (which must all belong to this destination). The result is
    /// clamped to [-1, 1] so summing several virtual channels into one speaker
    /// cannot overflow the downstream PCM conversion.</summary>
    public static void MixRoutesInto(
        ReadOnlySpan<float> virtualFrames,
        int virtualChannels,
        int frameCount,
        int destinationChannels,
        IReadOnlyList<AudioRoute> destinationRoutes,
        Span<float> destination)
    {
        MixRoutesInto(
            virtualFrames,
            virtualChannels,
            frameCount,
            destinationChannels,
            destinationRoutes,
            ReadOnlySpan<float>.Empty,
            destination);
    }

    /// <summary>Same as <see cref="MixRoutesInto(ReadOnlySpan{float}, int, int, int, IReadOnlyList{AudioRoute}, Span{float})"/>
    /// but applies a per-destination-channel gain before the final clamp.
    /// Channels without a gain entry (or with a gain of 1) pass through
    /// unchanged.</summary>
    public static void MixRoutesInto(
        ReadOnlySpan<float> virtualFrames,
        int virtualChannels,
        int frameCount,
        int destinationChannels,
        IReadOnlyList<AudioRoute> destinationRoutes,
        ReadOnlySpan<float> destinationGains,
        Span<float> destination)
    {
        var sampleCount = frameCount * destinationChannels;
        destination[..sampleCount].Clear();
        if (frameCount <= 0 || destinationChannels <= 0) return;

        for (var r = 0; r < destinationRoutes.Count; r++)
        {
            var route = destinationRoutes[r];
            var sourceChannel = route.VirtualChannel;
            var targetChannel = route.DestinationChannel;
            if (sourceChannel < 0 || sourceChannel >= virtualChannels) continue;
            if (targetChannel < 0 || targetChannel >= destinationChannels) continue;

            var gain = targetChannel < destinationGains.Length ? destinationGains[targetChannel] : 1f;
            if (!float.IsFinite(gain)) gain = 1f;
            else if (gain < 0f) gain = 0f;
            else if (gain > 1f) gain = 1f;
            if (gain == 0f) continue;

            for (var frame = 0; frame < frameCount; frame++)
                destination[frame * destinationChannels + targetChannel] +=
                    virtualFrames[frame * virtualChannels + sourceChannel] * gain;
        }

        for (var i = 0; i < sampleCount; i++)
        {
            var value = destination[i];
            if (float.IsNaN(value)) value = 0f;
            destination[i] = Math.Clamp(value, -1f, 1f);
        }
    }
}
