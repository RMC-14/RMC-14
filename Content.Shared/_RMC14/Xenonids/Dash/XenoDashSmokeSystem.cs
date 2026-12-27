using Content.Shared._RMC14.Xenonids.Effects;
using Content.Shared._RMC14.Xenonids.Invisibility;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Throwing;
using Robust.Shared.Network;

namespace Content.Shared._RMC14.Xenonids.Dash;

public sealed partial class XenoDashSmokeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoEffectSystem _xenoEffect = default!;

    private EntityQuery<ThrownItemComponent> _thrownItemQuery;
    private EntityQuery<XenoComponent> _xenoQuery;
    private EntityQuery<XenoLeapingComponent> _xenoLeapingQuery;

    public override void Initialize()
    {
        _thrownItemQuery = GetEntityQuery<ThrownItemComponent>();
        _xenoQuery = GetEntityQuery<XenoComponent>();
        _xenoLeapingQuery = GetEntityQuery<XenoLeapingComponent>();

        SubscribeLocalEvent<XenoActiveDashSmokeComponent, MoveEvent>(OnMove);
    }

    private void OnMove(Entity<XenoActiveDashSmokeComponent> ent, ref MoveEvent args)
    {
        if (!ent.Comp.Running)
            return;

        if (_net.IsClient && !_xenoEffect.CanPredict(ent))
            return;

        if (!_xenoLeapingQuery.HasComp(ent) && !_thrownItemQuery.HasComp(ent))
        {
            RemCompDeferred<XenoActiveDashSmokeComponent>(ent);
            return;
        }

        if (_transform.GetMoverCoordinates(ent).SnapToGrid(EntityManager) == ent.Comp.Origin)
            return;

        RemCompDeferred<XenoActiveDashSmokeComponent>(ent);
        if (!TryComp(ent, out XenoDashSmokeComponent? smoke))
            return;

        var large = _xenoQuery.TryComp(ent, out var xeno) && xeno.Tier >= smoke.LargeTier;
        _xenoEffect.SpawnAt(ent, ent.Comp.Origin, large ? smoke.SmokeLarge : smoke.Smoke);
    }

    public void StartDash(EntityUid xeno)
    {
        if (_net.IsClient && !_xenoEffect.CanPredict(xeno))
            return;

        if (HasComp<XenoActiveInvisibleComponent>(xeno))
            return;

        if (!TryComp(xeno, out XenoDashSmokeComponent? smoke) ||
            !_xenoQuery.TryComp(xeno, out var xenoComp) ||
            xenoComp.Tier < smoke.MinTier ||
            xenoComp.Tier > smoke.MaxTier)
        {
            return;
        }

        var dash = EnsureComp<XenoActiveDashSmokeComponent>(xeno);
        dash.Origin = _transform.GetMoverCoordinates(xeno).SnapToGrid(EntityManager);
    }
}
