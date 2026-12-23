using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.EntityPreset;

/// <summary>
/// Applies on pre spawned ghost roles.
/// </summary>
[RegisterComponent]
[Access(typeof(EntityPresetSystem))]
public sealed partial class EquipEntityPresetComponent : Component
{
    [DataField(required: true)]
    public EntProtoId<EntityPresetComponent> Preset;
}
