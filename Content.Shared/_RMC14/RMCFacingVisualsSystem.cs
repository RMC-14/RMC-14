using Robust.Shared.GameStates;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14;

[RegisterComponent, NetworkedComponent]
[Access(typeof(RMCFacingVisualsSystem))]
public sealed partial class RMCFacingVisualsComponent : Component;

[Serializable, NetSerializable]
public enum RMCFacingVisuals : byte
{
    Facing,
}

public sealed class RMCFacingVisualsSystem : EntitySystem
{
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCFacingVisualsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<RMCFacingVisualsComponent, MoveEvent>(OnMove);
    }

    private void OnStartup(Entity<RMCFacingVisualsComponent> ent, ref ComponentStartup args)
    {
        _appearance.SetData(ent, RMCFacingVisuals.Facing, Transform(ent).LocalRotation.GetCardinalDir());
    }

    private void OnMove(Entity<RMCFacingVisualsComponent> ent, ref MoveEvent args)
    {
        if (args.NewRotation != args.OldRotation)
            _appearance.SetData(ent, RMCFacingVisuals.Facing, args.NewRotation.GetCardinalDir());
    }
}
