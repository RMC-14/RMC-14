using Content.Shared.Body.Part;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Embeds;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedForeignObjectEmbeddedSystem))]
public sealed partial class ForeignObjectEmbeddedComponent : Component
{
    [DataField, AutoNetworkedField]
    public int StackCount;

    [DataField, AutoNetworkedField]
    public List<ForeignObjectEmbeddedEntry> Entries = new();
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial class ForeignObjectEmbeddedEntry
{
    [DataField]
    public string SourceId { get; set; } = string.Empty;

    [DataField]
    public BodyPartType BodyPart { get; set; } = BodyPartType.Torso;

    [DataField]
    public BodyPartSymmetry Symmetry { get; set; } = BodyPartSymmetry.None;

    [DataField]
    public int Quantity { get; set; } = 1;
}
