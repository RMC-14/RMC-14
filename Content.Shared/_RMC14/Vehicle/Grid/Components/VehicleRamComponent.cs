using System;
using System.Collections.Generic;
using Content.Shared._RMC14.Stun;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Vehicle;

[RegisterComponent]
[Access(typeof(GridVehicleMoverSystem))]
public sealed partial class VehicleRamComponent : Component
{
    [DataField]
    public RMCSizes DamageTakenMinimumSize = RMCSizes.Big;

    [DataField]
    public DamageSpecifier DamageTaken = new() { DamageDict = { ["Blunt"] = 60 } };

    [DataField]
    public TimeSpan BlockedCooldown = TimeSpan.FromSeconds(0.45);

    [DataField]
    public float MomentumPenalty = 0.8f;

    [DataField]
    public Dictionary<int, float> TrampleTierPercent = new()
    {
        [1] = 22.5f,
        [2] = 18f,
        [3] = 13.5f,
    };

    [DataField]
    public float TrampleOtherTierPercent = 10f;

    [DataField]
    public float TrampleMultiplier = 0.2f;

    [DataField]
    public float TrampleArmorDivisor = 12f;

    [DataField]
    public float TrampleMinPercent = 5f;

    [DataField]
    public ProtoId<DamageTypePrototype> TrampleDamageType = "Blunt";
}
