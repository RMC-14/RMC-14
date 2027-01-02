using Content.Shared._RMC14.Dropship.Matrix;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Dropship.Weapon;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(SharedDropshipWeaponSystem))]
public sealed partial class DropshipTerminalWeaponsComponent : Component
{
    [DataField, AutoNetworkedField]
    public Screen ScreenOne;

    [DataField, AutoNetworkedField]
    public Screen ScreenTwo;

    [DataField, AutoNetworkedField]
    public EntityUid? Target;

    [DataField, AutoNetworkedField]
    public Vector2i Offset;

    [DataField, AutoNetworkedField]
    public Vector2i OffsetLimit = new(12, 12);

    [DataField, AutoNetworkedField]
    public List<TargetEnt> Targets = new();

    [DataField, AutoNetworkedField]
    public int TargetsPage;

    [DataField, AutoNetworkedField]
    public List<TargetEnt> Medevacs = new();

    [DataField, AutoNetworkedField]
    public int MedevacsPage;

    [DataField, AutoNetworkedField]
    public List<TargetEnt> Fultons = new();

    [DataField, AutoNetworkedField]
    public int FultonsPage;

    [DataField, AutoNetworkedField]
    public bool NightVision;

    [DataField, AutoNetworkedField]
    public DropshipMatrixUpgrade Matrix;

    [DataField]
    public float WideMatrixCameraScale = 1.5f;

    [DataField, AutoNetworkedField]
    public TimeSpan LingeringCameraDuration = TimeSpan.FromSeconds(5);

    [DataRecord]
    [Serializable, NetSerializable]
    public partial record struct Screen(
        DropshipTerminalWeaponsScreen State,
        NetEntity? Weapon,
        NetEntity? System,
        bool QuickMode
    );

    [DataRecord]
    [Serializable, NetSerializable]
    public readonly partial record struct TargetEnt(
        NetEntity Id,
        string Name
    );
}
