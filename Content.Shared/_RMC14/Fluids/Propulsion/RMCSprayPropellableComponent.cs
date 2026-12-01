using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Fluids.Propulsion;

/// <summary>
///     A strap that is propelled when someone buckled to it uses a <see cref="RMCSprayPropellantComponent"/>.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(RMCSprayPropulsionSystem))]
public sealed partial class RMCSprayPropellableComponent : Component
{
    /// <summary>
    ///     How far to throw the strap, friction takes about one tile off of this.
    /// </summary>
    [DataField]
    public float Distance = 10;

    [DataField]
    public float Speed = 8;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextPropel;

    /// <summary>
    ///     Hitting an obstacle within this distance makes the rider crash.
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
