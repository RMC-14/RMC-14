using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Body.Zones;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCTargetZoneSystem))]
public sealed partial class RMCTargetZoneComponent : Component
{
    // nobody else needs to know where a player is aiming, so it is only networked to its owner
    public override bool SendOnlyToOwner => true;

    [DataField, AutoNetworkedField]
    public RMCTargetZone Selected = RMCTargetZone.Chest;

    /// <summary>
    ///     how often punches and slashes land on the aimed zone instead of a random other limb
    ///     weapons always land on it
    /// </summary>
    [DataField, AutoNetworkedField]
    public float UnarmedAimChance = 0.7f;

    /// <summary>
    ///     where punches and slashes go when they land on a limb the target doesnt have
    ///     null means they lose their damage
    /// </summary>
    [DataField, AutoNetworkedField]
    public RMCTargetZone? UnarmedMissingLimbZone;
}
