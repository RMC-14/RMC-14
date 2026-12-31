using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Embeds;

[RegisterComponent, NetworkedComponent]
[Access(typeof(SharedForeignObjectEmbeddedSystem))]
public sealed partial class ForeignObjectEmbeddableComponent : Component
{
}
