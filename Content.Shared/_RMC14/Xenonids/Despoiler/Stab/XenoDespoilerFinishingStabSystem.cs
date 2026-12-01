using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared.Damage;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Stab;

public sealed class XenoDespoilerFinishingStabSystem : EntitySystem
{
    [Dependency] private readonly DamageableSystem _damageable = default!;

    private EntityQuery<UserAcidedComponent> _acidQuery;

    public override void Initialize()
    {
        _acidQuery = GetEntityQuery<UserAcidedComponent>();

        SubscribeLocalEvent<XenoFinishingTailStabComponent, XenoAfterTailStabEvent>(OnTailstabHit);
    }

    private void OnTailstabHit(Entity<XenoFinishingTailStabComponent> ent, ref XenoAfterTailStabEvent args)
    {
        if (!_acidQuery.TryComp(args.Hit, out var acidComp))
            return;

        var bonus = ent.Comp.TailStabDamagePerAcidTier * acidComp.Tier;
        if (bonus.GetTotal() <= 0)
            return;

        _damageable.TryChangeDamage(args.Hit, new DamageSpecifier(bonus), ignoreResistances: true, origin: ent, armorPiercing: acidComp.Tier * ent.Comp.APPerAcidTier);
    }
}
