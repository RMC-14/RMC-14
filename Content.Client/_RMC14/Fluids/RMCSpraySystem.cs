using System.Numerics;
using Content.Shared._RMC14.Fluids;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Timing;
using Robust.Client.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Client._RMC14.Fluids;

public sealed class RMCSpraySystem : SharedRMCSpraySystem
{
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly ItemToggleSystem _itemToggle = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solution = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly UseDelaySystem _useDelay = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RMCPredictedSprayComponent, AfterInteractEvent>(OnAfterInteract, after: [typeof(SolutionTransferSystem)]);
    }

    private void OnAfterInteract(Entity<RMCPredictedSprayComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !TryComp(ent, out SprayComponent? spray))
            return;

        // dont raise the spray attempt event here or the safety popup shows up twice
        if (HasComp<SpraySafetyComponent>(ent) && !_itemToggle.IsActivated(ent.Owner))
            return;

        if (TryComp(ent, out UseDelayComponent? useDelay) && _useDelay.IsDelayed((ent, useDelay)))
            return;

        if (!_solution.TryGetSolution(ent.Owner, SprayComponent.SolutionName, out _, out var solution) || solution.Volume <= 0)
            return;

        var origin = _transform.GetMapCoordinates(args.User);
        var delta = _transform.ToMapCoordinates(args.ClickLocation).Position - origin.Position;
        if (delta == Vector2.Zero)
            return;

        args.Handled = true;
        var direction = Vector2.Normalize(delta);

        // just one puff right away until the real ones show up
        var puff = EntityManager.PredictedSpawn(spray.SprayedPrototype, origin.Offset(direction * 0.75f), rotation: direction.ToWorldAngle());
        _sprite.SetColor(puff, solution.GetColor(_prototype).WithAlpha(1f));
        _audio.PlayPredicted(spray.SpraySound, ent, args.User, spray.SpraySound.Params.WithVariation(0.125f));

        if (useDelay != null)
            _useDelay.TryResetDelay((ent, useDelay));

        var ev = new RMCSprayedEvent(args.User, direction, args.Target == args.User, true);
        RaiseLocalEvent(ent, ref ev);
    }
}
