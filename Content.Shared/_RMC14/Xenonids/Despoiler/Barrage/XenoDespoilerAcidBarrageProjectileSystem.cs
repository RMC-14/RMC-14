using Content.Shared._RMC14.Entrenching;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Projectile.Spit;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Barrage;

public sealed class XenoDespoilerAcidBarrageProjectileSystem : EntitySystem
{
    [Dependency] private readonly EntityLookupSystem _entityLookup = default!;
    [Dependency] private readonly SharedXenoHiveSystem _hive = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly RMCMapSystem _rmcMap = default!;
    [Dependency] private readonly XenoSpitSystem _spit = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    private EntityQuery<UserAcidedComponent> _userAcidedQuery;

    private readonly HashSet<Entity<MobStateComponent>> _mobsNearby = new();

    public override void Initialize()
    {
        _userAcidedQuery = GetEntityQuery<UserAcidedComponent>();

        SubscribeLocalEvent<XenoDespoilerAcidBarrageProjectileComponent, ProjectileHitEvent>(OnHit);
        SubscribeLocalEvent<XenoDespoilerAcidBarrageProjectileComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnHit(Entity<XenoDespoilerAcidBarrageProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        if (_hive.FromSameHiveOrAlly(ent.Owner, args.Target))
            return;

        if (HasComp<BarricadeComponent>(args.Target))
        {
            TryAcid(ent, args.Target);
            return;
        }

        if (!_mobState.IsAlive(args.Target) && !_mobState.IsCritical(args.Target))
            return;

        if (!_userAcidedQuery.HasComp(args.Target))
            _spit.ApplyOrExtendAcid(args.Target, ent.Comp.Acid);

        ent.Comp.HitMob = true;
        Dirty(ent);

        if (_userAcidedQuery.TryComp(args.Target, out var acided))
        {
            _spit.EnhanceAcid(args.Target, 2);
            _spit.ReduceNextMultiplierTime((args.Target, acided), ent.Comp.AcidMultiplier);
        }

        _mobsNearby.Clear();
        _entityLookup.GetEntitiesInRange(args.Target.ToCoordinates(), 1.5f, _mobsNearby);

        foreach (var nearby in _mobsNearby)
        {
            if (nearby.Owner == args.Target)
                continue;

            if (_hive.FromSameHiveOrAlly(ent.Owner, nearby.Owner))
                continue;

            if (!_userAcidedQuery.HasComp(nearby))
                _spit.ApplyOrExtendAcid(nearby, ent.Comp.Acid);
        }
    }

    private void OnTerminating(Entity<XenoDespoilerAcidBarrageProjectileComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_net.IsClient)
            return;

        if (ent.Comp.HitMob || !TryComp(ent, out TransformComponent? xform))
            return;

        if (TerminatingOrDeleted(xform.ParentUid))
            return;

        if (_rmcMap.HasAnchoredEntityEnumerator<XenoDespoilerLingeringAcidComponent>(ent))
            return;

        var puddle = PredictedSpawnAtPosition(ent.Comp.LingeringAcidProto, xform.Coordinates);
        if (CompOrNull<ProjectileComponent>(ent)?.Shooter is not { } shooter)
            return;

        _hive.SetSameHive(shooter, puddle);
    }

    private void TryAcid(Entity<XenoDespoilerAcidBarrageProjectileComponent> acid, EntityUid target)
    {
        var time = _timing.CurTime;

        if (!HasComp<BarricadeComponent>(target))
            return;

        if (!EnsureComp<SprayAcidedComponent>(target, out var comp))
            _damage.TryChangeDamage(target, acid.Comp.ApplyBarricadeDamage, origin: acid);

        comp.Damage = acid.Comp.BarricadeDamage;
        comp.ExpireAt = time + acid.Comp.BarricadeDuration;
        Dirty(target, comp);
    }
}
