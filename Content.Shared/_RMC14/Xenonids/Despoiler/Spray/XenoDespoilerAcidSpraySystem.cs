using Content.Shared._RMC14.OnCollide;
using Content.Shared._RMC14.Xenonids.Projectile.Spit;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Mobs.Systems;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Spray;

public sealed class XenoDespoilerAcidSpraySystem : EntitySystem
{
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly XenoSpitSystem _xenoSpit = default!;

    private EntityQuery<UserAcidedComponent> _userAcidedQuery;

    public override void Initialize()
    {
        _userAcidedQuery = GetEntityQuery<UserAcidedComponent>();

        SubscribeLocalEvent<XenoDespoilerAcidSprayComponent, DamageCollideEvent>(OnCollide);
    }

    private void OnCollide(Entity<XenoDespoilerAcidSprayComponent> ent, ref DamageCollideEvent args)
    {
        var target = args.Target;
        if (_mobState.IsDead(target))
            return;

        if (ent.Comp.Caster is not { } despoiler ||
            !TryComp(despoiler, out XenoDespoilerComponent? despoilerComp))
        {
            return;
        }

        if (!_userAcidedQuery.HasComp(target))
            _xenoSpit.ApplyOrExtendAcid(target, despoilerComp.Acid);

        if (ent.Comp.EnhancesAcid && _userAcidedQuery.TryComp(target, out var acided))
            _xenoSpit.EnhanceAcid((target, acided), 2);
    }
}
