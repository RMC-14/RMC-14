using Content.Shared._RMC14.Prototypes;
using Robust.Shared.Prototypes;

// ReSharper disable CheckNamespace
namespace Content.Shared.Roles;

public sealed partial class AntagPrototype : ICMSpecific
{
    [DataField]
    public bool IsCM { get; }

    /// <summary>
    /// Optional starting gear used for character preview when no jobs are selected.
    /// </summary>
    [DataField]
    public ProtoId<StartingGearPrototype>? PreviewStartingGear { get; private set; }
}
