using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Fluids.Propulsion;

/// <summary>
///     something you sit on that goes flying when you spray a <see cref="RMCSprayPropellantComponent"/>
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(RMCSprayPropulsionSystem))]
public sealed partial class RMCSprayPropellableComponent : Component
{
    /// <summary>
    ///     how far it gets thrown but friction eats about a tile of it
    /// </summary>
    [DataField]
    public float Distance = 10;

    [DataField]
    public float Speed = 8;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextPropel;

    /// <summary>
    ///     hit something within this distance and you crash
    /// </summary>
    [DataField]
    public float CrashDistance = 6;

    [DataField]
    public DamageSpecifier CrashDamage = new() { DamageDict = { ["Blunt"] = 10 } };

    [DataField]
    public TimeSpan CrashStun = TimeSpan.FromSeconds(6);

    [DataField]
    public TimeSpan CrashStutter = TimeSpan.FromSeconds(12);

    [DataField]
    public float CrashThrowDistance = 3;

    [DataField]
    public float CrashThrowSpeed = 3;

    [DataField]
    public SoundSpecifier CrashSound = new SoundPathSpecifier("/Audio/Weapons/punch1.ogg");
}
