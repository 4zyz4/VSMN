namespace VSMN.Core.Audio;

/// <summary>Semantic role of one audio channel. Virtual layouts map routes by
/// role, so switching 4.0 &lt;-&gt; 5.1 keeps the rear speakers wired correctly.</summary>
public enum SpeakerRole
{
    Unknown = 0,
    Mono,
    FrontLeft,
    FrontRight,
    Center,
    Lfe,
    BackLeft,
    BackRight,
    SideLeft,
    SideRight,
    FrontLeftOfCenter,
    FrontRightOfCenter,
    BackCenter,
    TopCenter,
    TopFrontLeft,
    TopFrontCenter,
    TopFrontRight,
    TopBackLeft,
    TopBackCenter,
    TopBackRight,
}
