using System.Numerics;
using Content.Shared._RMC14.Stealth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Despoiler.Barrage;
using Content.Shared._RMC14.Xenonids.Hook;
using Content.Shared._RMC14.Xenonids.Projectile;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Ball;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Dissolver;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Scattered;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Shotgun;
using Content.Shared._RMC14.Xenonids.TailSeize;
using Content.Shared.Actions.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed partial class XenoAbilityPreviewSystem
{
    [Dependency] private XenoDespoilerAcidBarrageSystem _barrage = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private XenoProjectilePreviewSystem _projectiles = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private XenoSystem _xeno = default!;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public readonly List<Vector2> Spread = new();
    public readonly List<Vector2> DeadZone = new();
    public ProjectileFlight? Flight { get; private set; }

    private void UpdateTailSeize(Entity<XenoTailSeizeComponent> xeno, EntityUid action, MapCoordinates mouse)
    {
        if (TryComp(xeno, out MeleeWeaponComponent? melee) && _timing.CurTime < melee.NextAttack)
            Ready = false;

        if (!TryGetAim(xeno, mouse, out var origin, out var direction, out _) ||
            !_projectiles.TryGetFlight(
                xeno,
                xeno.Comp.Projectile,
                origin,
                direction,
                xeno.Comp.Speed,
                out var flight,
                target: GetProjectileTarget(xeno, action, mouse),
                pierces: uid => _xeno.CanAbilityAttackTarget(xeno, uid),
                pierced: _targets))
        {
            return;
        }

        _targets.RemoveWhere(HasComp<XenoHookedComponent>);
        Flight = flight;
    }

    private void UpdateBombard(Entity<XenoBombardComponent> xeno, MapCoordinates mouse)
    {
        if (!TryGetAim(xeno, mouse, out var origin, out var direction, out var distance))
            return;

        var range = Math.Min(xeno.Comp.Range, distance);
        if (_projectiles.TryGetFlight(xeno, xeno.Comp.Projectile, origin, direction, XenoBombardSystem.ProjectileSpeed, out var flight, maxRange: range))
            Flight = flight with { Distance = Math.Min(flight.Distance, range) };
    }

    private void UpdateShot(EntityUid xeno, EntityUid action, EntProtoId projectile, float speed, MapCoordinates mouse)
    {
        if (!TryGetAim(xeno, mouse, out var origin, out var direction, out _) ||
            !_projectiles.TryGetFlight(
                xeno,
                projectile,
                origin,
                direction,
                speed,
                out var flight,
                target: GetProjectileTarget(xeno, action, mouse)))
        {
            return;
        }

        if (flight.Blocker is { } hit && _xeno.CanAbilityAttackTarget(xeno, hit))
        {
            _targets.Add(hit);
            flight = flight with { Blocker = null };
        }

        Flight = flight;
    }

    private void UpdateBarrage(EntityUid xeno)
    {
        if (!HasComp<XenoDespoilerArmedBarrageComponent>(xeno) ||
            !_barrage.TryGetBarrageAction(xeno, out var action, out var ev))
        {
            return;
        }

        Ready = IsReady(xeno, action, ev);
        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (!TryGetAim(xeno, mouse, out var origin, out var direction, out _))
            return;

        _projectiles.GetSpread(xeno, ev.ProjectileId.Id, origin, direction, ev.ScatterDegrees, ev.ProjectileSpeed, Spread, ev.RandomMaxRange);
        if (Spread.Count == 0)
            return;

        var minimum = _projectiles.GetMinimumRange(ev.ProjectileId.Id);
        foreach (var point in Spread)
        {
            var delta = point - origin.Position;
            DeadZone.Add(delta.Length() > minimum ? origin.Position + delta.Normalized() * minimum : point);
        }

        Spread[0] = DeadZone[1];
        Spread[^1] = DeadZone[^2];
    }

    private void UpdateAcidBall(Entity<XenoAcidBallComponent> xeno, MapCoordinates mouse)
    {
        UpdateBurst(xeno, xeno.Comp.ProjectileId, xeno.Comp.Speed, xeno.Comp.MaxRange, null, mouse);
    }

    private void UpdateAcidShotgun(Entity<XenoAcidShotgunComponent> xeno, MapCoordinates mouse)
    {
        UpdateSpread(xeno, xeno.Comp.ProjectileId, xeno.Comp.Speed, xeno.Comp.MaxDeviation, mouse);
    }

    private void UpdateScatteredSpit(Entity<XenoScatteredSpitComponent> xeno, MapCoordinates mouse)
    {
        UpdateSpread(xeno, xeno.Comp.ProjectileId, xeno.Comp.Speed, xeno.Comp.MaxDeviation, mouse);
    }

    private void UpdateDissolverBombard(
        Entity<XenoDissolverBombardComponent> xeno,
        EntityUid action,
        XenoDissolverBombardActionEvent ev,
        MapCoordinates mouse)
    {
        var spit = ev.BaseSpit;
        if (ev.SpitTypePerChargeLevel.Length > xeno.Comp.StoredAcid)
            spit = ev.SpitTypePerChargeLevel[xeno.Comp.StoredAcid];

        if (ev.MaxDistance is { } maxDistance)
            UpdateBurst(xeno, spit, ev.Speed, maxDistance, GetProjectileTarget(xeno, action, mouse), mouse);
        else if (ev.ExtraProjectiles > 0)
            UpdateSpread(xeno, spit, ev.Speed, ev.Scatter, mouse);
    }

    private void UpdateSpread(EntityUid xeno, EntProtoId projectile, float speed, Angle spread, MapCoordinates mouse)
    {
        if (TryGetAim(xeno, mouse, out var origin, out var direction, out _))
            _projectiles.GetSpread(xeno, projectile, origin, direction, spread, speed, Spread);
    }

    private void UpdateBurst(
        EntityUid xeno,
        EntProtoId projectile,
        float speed,
        float maxDistance,
        EntityUid? target,
        MapCoordinates mouse)
    {
        if (!TryGetAim(xeno, mouse, out var origin, out var direction, out var distance) ||
            !_projectiles.TryGetFlight(
                xeno,
                projectile,
                origin,
                direction,
                speed,
                out var flight,
                stopDistance: Math.Min(maxDistance, distance),
                target: target))
        {
            return;
        }

        Flight = flight;
        if (!flight.Projectile.TryComp<XenoProjectileBurstPreviewComponent>(out var burst, _componentFactory))
            return;

        var end = origin.Offset(direction * flight.Distance);
        if (burst.DirectHit && GetDirectHit(end) is { } hit)
        {
            _targets.Add(hit);
            return;
        }

        _projectiles.GetSpread(xeno, burst.Projectile, end, direction, burst.Spread, burst.Speed, Spread);
    }

    private EntityUid? GetDirectHit(MapCoordinates burst)
    {
        _mobs.Clear();
        _lookup.GetEntitiesInRange(burst, MathF.Sqrt(0.5f), _mobs);
        EntityUid? downed = null;
        foreach (var mob in _mobs)
        {
            var delta = _transform.GetMapCoordinates(mob).Position - burst.Position;
            if (Math.Abs(delta.X) > 0.5f ||
                Math.Abs(delta.Y) > 0.5f ||
                _mobState.IsDead(mob) ||
                HasComp<EntityActiveInvisibleComponent>(mob))
            {
                continue;
            }

            if (!_standing.IsDown(mob))
                return mob;

            downed ??= mob;
        }

        return downed;
    }

    private bool TryGetAim(
        EntityUid xeno,
        MapCoordinates mouse,
        out MapCoordinates origin,
        out Vector2 direction,
        out float distance)
    {
        origin = _transform.GetMapCoordinates(xeno);
        var delta = mouse.Position - origin.Position;
        distance = delta.Length();
        direction = default;
        if (mouse.MapId != origin.MapId || distance <= 0f)
            return false;

        direction = delta / distance;
        return true;
    }

    private EntityUid? GetProjectileTarget(EntityUid player, EntityUid action, MapCoordinates mouse)
    {
        if (!TryComp(action, out EntityTargetActionComponent? entityTarget) ||
            GetVisibleTarget(player, (action, entityTarget), mouse) is not { } target)
        {
            return null;
        }

        if (HasComp<MobStateComponent>(target) && !_xeno.CanAbilityAttackTarget(player, target))
            return null;

        return target;
    }
}
