using Robust.Shared.GameObjects;
using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Tools;

[RegisterComponent, AutoGenerateComponentState]
public sealed partial class BreachingHammerComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan WallDoAfterTime = TimeSpan.FromSeconds(5);

    [DataField, AutoNetworkedField]
    public TimeSpan ReinforcedDoAfterTime = TimeSpan.FromSeconds(10);

    [DataField, AutoNetworkedField]
    public TimeSpan GrinderDoAfterTime = TimeSpan.FromSeconds(3);

    [DataField]
    public string WallPopupStart = "breaching-hammer-start";

    [DataField]
    public SoundSpecifier DomolishSound = new SoundPathSpecifier("/Audio/_RMC14/Effects/hammerhit1.ogg");
}
