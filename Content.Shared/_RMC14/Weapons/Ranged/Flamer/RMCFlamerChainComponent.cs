using Content.Shared._RMC14.Line;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Weapons.Ranged.Flamer;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RMCFlamerChainComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId Spawn = "RMCTileFire";

    [DataField, AutoNetworkedField]
    public List<LineTile> Tiles = new();

    [DataField]
    public EntityUid? Chain;

    [DataField, AutoNetworkedField]
    public ProtoId<ReagentPrototype> Reagent = "RMCNapalmUT";

    [DataField, AutoNetworkedField]
    public int MinIntensity = 1;

    [DataField, AutoNetworkedField]
    public int MaxIntensity = 20;

    [DataField, AutoNetworkedField]
    public int MinDuration = 1;

    [DataField, AutoNetworkedField]
    public int MaxDuration = 24;

    [DataField, AutoNetworkedField]
    public int FuelPressure = 1;

    [DataField, AutoNetworkedField]
    public bool FirePenetrating;

    [DataField, AutoNetworkedField]
    public bool Smoke;

    [DataField]
    public FixedPoint2 SmokeUnitsPerTile = 35;

    [DataField]
    public float SmokeDuration = 30f;

    [DataField]
    public int SmokeSpread = 1;

    [DataField, AutoNetworkedField]
    public int TilesPlaced;
}
