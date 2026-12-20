namespace VSMN.Core.Audio;

/// <summary>One audio channel on a virtual layout, a local endpoint or a web client.
/// StageX/StageY are only meaningful for virtual layout channels and live in
/// the normalized range [-1, 1] (x: left..right, y: front..rear).</summary>
public sealed record ChannelDefinition(
    int Index,
    string Code,
    string Name,
    string EnglishName,
    SpeakerRole Role,
    double StageX = 0,
    double StageY = 0)
{
    public bool IsLfe => Role == SpeakerRole.Lfe;
}
