using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeAnnouncementComponent : Component
{
    [DataField]
    public List<string> OverwatchLines = new()
    {
        "Xenos spoted near your position.",
        "Hold position, contacts inbound.",
        "{0}, respond.",
        "Queen inbound to your position!",
        "Push forward, now!",
        "Fall back immidiately!",
    };

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_RMC14/Effects/tech_notification.ogg");
}
