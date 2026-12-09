using Content.Shared._RMC14.Body.Limbs;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Body.Bones;

/// <summary>
///     a stack of splints that go on the limb the user is aiming at to hold a broken bone in place,
///     each limb takes one from the stack
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCBonesSystem))]
public sealed partial class RMCSplintComponent : Component
{
    /// <summary>
    ///     what goes on the limb,
    ///     a nanosplint never comes apart when the limb gets hit
    /// </summary>
    [DataField, AutoNetworkedField]
    public RMCLimbFlags Flags = RMCLimbFlags.Splinted;

    /// <summary>
    ///     how long splinting someone else takes before the medical skill speeds it up
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Delay = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     how long splinting yourself takes before the medical skill speeds it up
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan SelfDelay = TimeSpan.FromSeconds(15);

    [DataField, AutoNetworkedField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/_RMC14/Medical/splint.ogg", AudioParams.Default.WithVolume(-12f).WithVariation(0.05f));
}
