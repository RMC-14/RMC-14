using Content.Shared._RMC14.Medical.Wounds;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Medical.Scanner;

/// <summary>
///     Pure scan state — no BUI dependency. Used by body scanner snapshots, stored medical
///     records, and as the payload inside <see cref="HealthScannerBuiState"/>.
/// </summary>
[DataRecord, Serializable, NetSerializable]
public readonly partial record struct HealthScanState(
    NetEntity Target,
    MobState State,
    DamageSpecifier Damage,
    List<Wound> Wounds,
    Dictionary<ProtoId<DamageGroupPrototype>, WoundType> WoundTypes,
    FixedPoint2 Blood,
    FixedPoint2 MaxBlood,
    float? Temperature,
    string Pulse,
    Solution? Chemicals,
    bool Bleeding,
    HealthScanDetailLevel DetailLevel,
    bool UnpredictedTemperature,
    List<HealthScanDisease>? Diseases = null
);

[DataRecord, Serializable, NetSerializable]
public readonly partial record struct HealthScanDisease(string Name, string Type, string Cure, int Stage, int MaxStage);

[ByRefEvent]
public readonly record struct HealthScanGetDiseasesEvent(List<HealthScanDisease> Diseases);

/// <summary>
///     Thin BUI wrapper around <see cref="HealthScanState"/> for the health analyzer live-update path.
/// </summary>
[Serializable, NetSerializable]
public sealed class HealthScannerBuiState(HealthScanState scanState) : BoundUserInterfaceState
{
    public readonly HealthScanState ScanState = scanState;
}

[Serializable, NetSerializable]
public enum HealthScannerUIKey
{
    Key
}

[Serializable, NetSerializable]
public enum HealthScanDetailLevel : byte
{
    HealthAnalyzer = 0,
    BodyScan = 1,
    Full = 2,
}
