using Content.Shared._RMC14.Xenonids.Despoiler.Acid;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Projectile.Spit;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Stunnable;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Spray;

public sealed class XenoDespoilerAcidSpraySystem : EntitySystem
{
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedXenoHiveSystem _xenoHive = default!;
    [Dependency] private readonly XenoSpitSystem _xenoSpit = default!;

    private EntityQuery<XenoDespoilerAcidImmunityComponent> _immunityQuery;
    private EntityQuery<MobStateComponent> _mobStateQuery;
    private EntityQuery<UserAcidedComponent> _userAcidedQuery;

    public override void Initialize()
    {
        _immunityQuery = GetEntityQuery<XenoDespoilerAcidImmunityComponent>();
        _mobStateQuery = GetEntityQuery<MobStateComponent>();
        _userAcidedQuery = GetEntityQuery<UserAcidedComponent>();

        SubscribeLocalEvent<XenoDespoilerAcidSprayComponent, StartCollideEvent>(OnCollide);
    }

    private void OnCollide(Entity<XenoDespoilerAcidSprayComponent> ent, ref StartCollideEvent args)
    {
        var target = args.OtherEntity;
        if (!_mobStateQuery.HasComp(target) ||
            _xenoHive.FromSameHiveOrAlly(ent.Owner, target) ||
            _immunityQuery.HasComp(target))
        {
            return;
        }

        _damageable.TryChangeDamage(target, ent.Comp.Damage, ignoreResistances: false, origin: ent.Comp.Caster);

        if (ent.Comp.Caster is { } despoiler &&
            TryComp(despoiler, out XenoDespoilerComponent? despoilerComp))
        {
            if (!_userAcidedQuery.HasComp(target))
                _xenoSpit.ApplyOrExtendAcid(target, despoilerComp.Acid, despoilerComp.AcidDuration);

            if (ent.Comp.EnhancesAcid && _userAcidedQuery.TryComp(target, out var acided))
                _xenoSpit.EnhanceAcid((target, acided), 2);
        }

        if (!ent.Comp.Stuns)
            return;

        _stun.TryParalyze(target, ent.Comp.StunDuration, true);

        var immunity = EnsureComp<XenoDespoilerAcidImmunityComponent>(target);
        var expires = _timing.CurTime + ent.Comp.GrantImmunityDuration;
        if (expires <= immunity.ExpiresAt)
            return;

        immunity.ExpiresAt = expires;
        Dirty(target, immunity);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<XenoDespoilerAcidImmunityComponent>();
        while (query.MoveNext(out var uid, out var immunity))
        {
            if (now >= immunity.ExpiresAt)
                RemCompDeferred<XenoDespoilerAcidImmunityComponent>(uid);
        }
    }
}
