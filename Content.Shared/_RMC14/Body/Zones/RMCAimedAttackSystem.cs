using Content.Shared._RMC14.Body.Limbs;
using Content.Shared.Damage.Components;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared._RMC14.Body.Zones;

/// <summary>
///     makes attacks land on the zone the attacker is aiming at
/// </summary>
public sealed class RMCAimedAttackSystem : EntitySystem
{
    [Dependency] private readonly RMCLimbHealthSystem _limbHealth = default!;
    [Dependency] private readonly RMCTargetZoneSystem _zone = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCLimbHealthComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<RMCLimbHealthComponent, ThrowHitByEvent>(OnThrowHitBy);
        SubscribeLocalEvent<ProjectileComponent, RMCGetLimbHitEvent>(OnProjectileGetLimbHit);
    }

    // raised on the target right before melee damage and after anything that cancels the swing
    private void OnAttacked(Entity<RMCLimbHealthComponent> ent, ref AttackedEvent args)
    {
        // mobs that cant aim keep hitting random limbs
        if (!TryComp(args.User, out RMCTargetZoneComponent? aimer))
            return;

        // a mob swinging with itself is a punch or slash so it only lands on the aimed zone some of the time
        var chance = args.Used == args.User ? aimer.UnarmedAimChance : 1f;
        _limbHealth.SetNextHit(ent.AsNullable(), RMCLimbHit.Aimed(aimer.Selected, chance));
    }

    // raised on the target right before the thrown damage
    private void OnThrowHitBy(Entity<RMCLimbHealthComponent> ent, ref ThrowHitByEvent args)
    {
        // only thrown items that hurt on hit which leaves out mobs flung into someone like xeno charges and lunges
        if (!HasComp<DamageOtherOnHitComponent>(args.Thrown))
            return;

        // whoever threw it hits exactly where they aim and anything nobody aimed mostly lands on the chest
        var hit = TryComp(args.Component.Thrower, out RMCTargetZoneComponent? aimer)
            ? RMCLimbHit.Aimed(aimer.Selected)
            : RMCLimbHit.Aimed(ent.Comp.UnaimedThrowZone, ent.Comp.UnaimedThrowZoneChance);

        _limbHealth.SetNextHit(ent.AsNullable(), hit);
    }

    // raised on the projectile when it damages someone
    // the shooters zone is read here when the shot lands so nothing gets stored on every bullet fired
    private void OnProjectileGetLimbHit(Entity<ProjectileComponent> ent, ref RMCGetLimbHitEvent args)
    {
        // anyone in the way who wasnt clicked takes a random limb
        if (!TryComp(ent, out TargetedProjectileComponent? targeted) || targeted.Target != args.Target)
            return;

        // gun shots land on the shooters zone and anything that cant aim like a sentry or a xeno projectile goes for the chest
        var zone = HasComp<GunComponent>(ent.Comp.Weapon) && ent.Comp.Shooter is { } shooter
            ? _zone.GetZone(shooter)
            : RMCTargetZone.Chest;

        args.Hit = RMCLimbHit.Aimed(zone);
    }
}
