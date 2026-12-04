using Content.Shared._RMC14.Body.Limbs;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Random;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Shared._RMC14.Body.Zones;

/// <summary>
///     makes attacks land on the zone the attacker is aiming at
/// </summary>
public sealed class RMCAimedAttackSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly RMCLimbHealthSystem _limbHealth = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly RMCTargetZoneSystem _zone = default!;

    private bool _zoneAccuracy;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCLimbHealthComponent, GettingAttackedAttemptEvent>(OnGettingAttackedAttempt);
        SubscribeLocalEvent<RMCLimbHealthComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<RMCLimbHealthComponent, ThrowHitByEvent>(OnThrowHitBy);
        SubscribeLocalEvent<RMCZoneAccuracyComponent, RMCProjectileAccuracyRolledEvent>(OnZoneAccuracyRolled);
        SubscribeLocalEvent<ProjectileComponent, RMCGetLimbHitEvent>(OnProjectileGetLimbHit);

        Subs.CVar(_config, RMCCVars.RMCZoneAccuracyEnabled, v => _zoneAccuracy = v, true);
    }

    // raised on the target before a swing so a weapon aimed at a limb the target doesnt have never swings
    private void OnGettingAttackedAttempt(Entity<RMCLimbHealthComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        // punches and slashes still swing and just lose their damage if they land on the missing limb
        if (args.Cancelled || args.Disarm || args.Weapon is not { } weapon || weapon == args.Attacker)
            return;

        if (TryBlockMissingLimbAttack(args.Attacker, ent))
            args.Cancelled = true;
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

    // raised on the target once a shot has rolled to hit it
    // decides whether the shot lands on the aimed zone or strays then takes off the hit chance for wherever it lands
    private void OnZoneAccuracyRolled(Entity<RMCZoneAccuracyComponent> ent, ref RMCProjectileAccuracyRolledEvent args)
    {
        if (!_zoneAccuracy ||
            !TryComp(args.Projectile, out ProjectileComponent? projectile) ||
            !TryComp(args.Projectile, out RMCProjectileAccuracyComponent? accuracy))
        {
            return;
        }

        var clicked = IsClickedTarget(args.Projectile, ent);
        var aimedPenalty = ent.Comp.PenalizeDirectHits
            ? ent.Comp.Penalties.GetValueOrDefault(GetAimedZone((args.Projectile, projectile)))
            : FixedPoint2.Zero;

        // a roll that only just hits strays onto a random limb and anyone who wasnt clicked always takes a random limb
        var direct = clicked && args.Accuracy - aimedPenalty - ent.Comp.NearMiss >= args.Roll;
        args.Accuracy -= direct
            ? aimedPenalty
            : ent.Comp.Penalties.GetValueOrDefault(PickStrayZone((args.Projectile, accuracy), ent));

        // only the server deals projectile damage so only it has to remember which shots strayed
        if (!clicked || _net.IsClient)
            return;

        if (direct)
            RemComp<RMCProjectileNearMissComponent>(args.Projectile);
        else if (args.Accuracy >= args.Roll)
            EnsureComp<RMCProjectileNearMissComponent>(args.Projectile);
    }

    // raised on the projectile when it damages someone and anything left unanswered lands on a random limb
    // the shooters zone is read here when the shot lands so nothing gets stored on every bullet fired
    private void OnProjectileGetLimbHit(Entity<ProjectileComponent> ent, ref RMCGetLimbHitEvent args)
    {
        // the clicked target takes the shot on the aimed zone unless it nearly missed
        if (IsClickedTarget(ent, args.Target) && !HasComp<RMCProjectileNearMissComponent>(ent))
        {
            args.Hit = RMCLimbHit.Aimed(GetAimedZone(ent));
            return;
        }

        // strays and anyone in the way land on the limb the accuracy roll picked so the hit chance they lost matches
        if (_zoneAccuracy &&
            HasComp<RMCZoneAccuracyComponent>(args.Target) &&
            TryComp(ent, out RMCProjectileAccuracyComponent? accuracy))
        {
            args.Hit = RMCLimbHit.Aimed(PickStrayZone((ent, accuracy), args.Target));
        }
    }

    /// <summary>
    ///     tells the attacker and returns true when they are aiming at a limb the target doesnt have
    ///     weapon swings and tail stabs at a missing limb dont happen at all
    /// </summary>
    public bool TryBlockMissingLimbAttack(EntityUid attacker, EntityUid target)
    {
        var zone = _zone.GetZone(attacker).ToDamageZone();
        if (!_limbHealth.IsMissing(target, zone))
            return false;

        var limb = Loc.GetString($"rmc-target-zone-{zone}");
        _popup.PopupClient(Loc.GetString("rmc-aimed-attack-missing-limb", ("limb", limb)), target, attacker);
        return true;
    }

    // whether this is the mob the shooter clicked on rather than someone in the way
    private bool IsClickedTarget(EntityUid projectile, EntityUid target)
    {
        return TryComp(projectile, out TargetedProjectileComponent? targeted) && targeted.Target == target;
    }

    // gun shots go for the shooters zone and anything that cant aim like a sentry or a xeno projectile goes for the chest
    private RMCTargetZone GetAimedZone(Entity<ProjectileComponent> projectile)
    {
        return HasComp<GunComponent>(projectile.Comp.Weapon) && projectile.Comp.Shooter is { } shooter
            ? _zone.GetZone(shooter)
            : RMCTargetZone.Chest;
    }

    // seeded off the same shot and target as the accuracy roll so client and server and the later hit all pick the same limb
    // the shot seed gets mixed first so where a stray lands has nothing to do with the roll
    private RMCTargetZone PickStrayZone(Entity<RMCProjectileAccuracyComponent> projectile, EntityUid target)
    {
        var shot = new SplitMix64(projectile.Comp.GunSeed).Next();
        var seed = shot ^ ((long) projectile.Comp.Tick << 32 | (uint) GetNetEntity(target).Id);
        return _limbHealth.PickWeightedZone(target, seed);
    }
}
