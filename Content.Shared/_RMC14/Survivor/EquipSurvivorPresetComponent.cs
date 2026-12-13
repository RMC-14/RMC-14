using Content.Shared._RMC14.EntityPreset;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Survivor;

/// <summary>
/// Does not apply on pre spawned ghost roles. Use EquipEntityPreset.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SurvivorSystem))]
public sealed partial class EquipSurvivorPresetComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId<EntityPresetComponent> Preset = "RMCSurvivorPresetCivilian";
}
