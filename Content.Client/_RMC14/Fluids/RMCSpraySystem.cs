using System.Numerics;
using Content.Shared._RMC14.Fluids;
using Content.Shared._RMC14.Weapons.Ranged.Flamer;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Timing;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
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
        SubscribeLocalEvent<RMCPredictedSprayComponent, GunShotEvent>(OnGunShot);
    }

    private void OnAfterInteract(Entity<RMCPredictedSprayComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled)
            return;

        var target = _transform.ToMapCoordinates(args.ClickLocation);
        args.Handled = PredictSpray(ent, args.User, target, args.Target == args.User);
    }

    // underbarrel ones only get here once the gun theyre on actually fired
    private void OnGunShot(Entity<RMCPredictedSprayComponent> ent, ref GunShotEvent args)
    {
        if (!TryComp(ent, out RMCSprayAmmoProviderComponent? ammo))
            return;

        PredictSpray(ent, args.User, _transform.ToMapCoordinates(args.ToCoordinates), ammo.HitUser);
    }

    private bool PredictSpray(EntityUid ent, EntityUid user, MapCoordinates target, bool hitUser)
    {
        if (!TryComp(ent, out SprayComponent? spray))
            return false;

        // check the safety first or its popup shows up twice
        if (HasComp<SpraySafetyComponent>(ent) && !_itemToggle.IsActivated(ent))
            return false;

        var attempt = new SprayAttemptEvent(user);
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
            return false;

        if (TryComp(ent, out UseDelayComponent? useDelay) && _useDelay.IsDelayed((ent, useDelay)))
            return false;

        if (!_solution.TryGetSolution(ent, SprayComponent.SolutionName, out _, out var solution) || solution.Volume <= 0)
            return false;

        var origin = _transform.GetMapCoordinates(user);
        var delta = target.Position - origin.Position;
        if (delta == Vector2.Zero)
            return false;

        var direction = Vector2.Normalize(delta);

        // just one puff right away until the real ones show up
        var puff = EntityManager.PredictedSpawn(spray.SprayedPrototype, origin.Offset(direction * 0.75f), rotation: direction.ToWorldAngle());
        _sprite.SetColor(puff, solution.GetColor(_prototype).WithAlpha(1f));
        _audio.PlayPredicted(spray.SpraySound, ent, user, spray.SpraySound.Params.WithVariation(0.125f));

        if (useDelay != null)
            _useDelay.TryResetDelay((ent, useDelay));

        var ev = new RMCSprayedEvent(user, direction, hitUser, true);
        RaiseLocalEvent(ent, ref ev);
        return true;
    }
}
