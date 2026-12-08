using Content.Shared._RMC14.Body.Limbs;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Random;
using Content.Shared._RMC14.Weapons.Ranged;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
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
        // after the gun system since spits are seeded off the shot and both have to share the same order
        SubscribeLocalEvent<GunComponent, AmmoShotEvent>(OnGunAmmoShot, after: [typeof(CMGunSystem)]);
        SubscribeLocalEvent<RMCTargetZoneComponent, AmmoShotEvent>(OnAimerAmmoShot, after: [typeof(CMGunSystem)]);
        SubscribeLocalEvent<RMCZoneAccuracyComponent, RMCProjectileAccuracyRolledEvent>(OnZoneAccuracyRolled);
        SubscribeLocalEvent<ProjectileComponent, RMCGetLimbHitEvent>(OnProjectileGetLimbHit);

        Subs.CVar(_config, RMCCVars.RMCZoneAccuracyEnabled, v => _zoneAccuracy = v, true);
    }

    // raised on the target before a swing so a weapon aimed at a limb the target doesnt have never swings
    private void OnGettingAttackedAttempt(Entity<RMCLimbHealthComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        // punches and slashes still swing and either lose their damage on the missing limb or land somewhere else like the chest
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
        var hit = args.Used == args.User
            ? RMCLimbHit.Aimed(aimer.Selected, aimer.UnarmedAimChance, aimer.UnarmedMissingLimbZone)
            : RMCLimbHit.Aimed(aimer.Selected);

        _limbHealth.SetNextHit(ent.AsNullable(), hit);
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

    // raised on the gun once it fires and saves where the shooter is aiming on each projectile so changing zone mid flight does nothing
    private void OnGunAmmoShot(Entity<GunComponent> ent, ref AmmoShotEvent args)
    {
        var extraPellets = 0;
        foreach (var projectile in args.FiredProjectiles)
        {
            if (extraPellets > 0)
            {
                extraPellets--;
                continue;
            }

            if (TryComp(projectile, out ProjectileSpreadComponent? spread))
                extraPellets = spread.Count - 1;

            // sentries and anything else that cant aim leave it on the chest
            if (TryComp(projectile, out ProjectileComponent? shot) &&
                TryComp(shot.Shooter, out RMCTargetZoneComponent? aimer))
            {
                EnsureComp<RMCProjectileAimComponent>(projectile).Zone = aimer.Selected;
            }
        }
    }

    // raised on a xeno once it spits and saves the limb the spit goes for so its client and the server agree
    private void OnAimerAmmoShot(Entity<RMCTargetZoneComponent> ent, ref AmmoShotEvent args)
    {
        // only the first projectile is the spit itself and the rest are extra droplets that go for the chest
        if (args.FiredProjectiles.Count == 0)
            return;

        var spit = args.FiredProjectiles[0];
        if (!HasComp<RMCProjectileScrambledZoneComponent>(spit) ||
            !TryComp(spit, out TargetedProjectileComponent? targeted) ||
            !TryComp(spit, out RMCProjectileAccuracyComponent? accuracy))
        {
            return;
        }

        // the spit goes for any limb but the one the xeno is aiming at
        EnsureComp<RMCProjectileAimComponent>(spit).Zone = PickSpitZone((spit, accuracy), targeted.Target, ent.Comp.Selected);
    }

    // raised on the target once a shot has rolled to hit it
    // decides whether the shot lands on the aimed zone or strays then takes off the hit chance for wherever it lands
    private void OnZoneAccuracyRolled(Entity<RMCZoneAccuracyComponent> ent, ref RMCProjectileAccuracyRolledEvent args)
    {
        if (!_zoneAccuracy || !TryComp(args.Projectile, out RMCProjectileAccuracyComponent? accuracy))
            return;

        var clicked = IsClickedTarget(args.Projectile, ent);
        var aimedPenalty = clicked && ent.Comp.PenalizeDirectHits
            ? ent.Comp.Penalties.GetValueOrDefault(GetAimedZone(args.Projectile))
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
        {
            if (TryComp(args.Projectile, out RMCProjectileAimComponent? aim))
                aim.NearMiss = false;
        }
        else if (args.AlreadyHit || args.Accuracy >= args.Roll)
        {
            EnsureComp<RMCProjectileAimComponent>(args.Projectile).NearMiss = true;
        }
    }

    // raised on the projectile when it damages someone and anything left unanswered lands on a random limb
    private void OnProjectileGetLimbHit(Entity<ProjectileComponent> ent, ref RMCGetLimbHitEvent args)
    {
        // the clicked target takes the shot where it was aimed unless it nearly missed
        var aim = CompOrNull<RMCProjectileAimComponent>(ent);
        if (IsClickedTarget(ent, args.Target) && aim?.NearMiss != true)
        {
            args.Hit = RMCLimbHit.Aimed(aim?.Zone ?? RMCTargetZone.Chest);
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

    /// <summary>
    ///     a point blank shot lands on the zone the shooter aims at extra pellets included
    ///     call it right before each projectile hits
    /// </summary>
    public void AimPointBlank(EntityUid projectile, EntityUid shooter)
    {
        EnsureComp<RMCProjectileAimComponent>(projectile).Zone = _zone.GetZone(shooter);
    }

    // whether this is the mob the shooter clicked on rather than someone in the way
    private bool IsClickedTarget(EntityUid projectile, EntityUid target)
    {
        return TryComp(projectile, out TargetedProjectileComponent? targeted) && targeted.Target == target;
    }

    // where the shot was aimed when it got fired and anything that cant aim like a sentry or an extra pellet goes for the chest
    private RMCTargetZone GetAimedZone(EntityUid projectile)
    {
        return CompOrNull<RMCProjectileAimComponent>(projectile)?.Zone ?? RMCTargetZone.Chest;
    }

    private RMCTargetZone PickStrayZone(Entity<RMCProjectileAccuracyComponent> projectile, EntityUid target)
    {
        return _limbHealth.PickWeightedZone(target, GetShotSeed(projectile, target));
    }

    // mixed one more step than a stray so where a spit lands has nothing to do with where it would stray
    private RMCTargetZone PickSpitZone(Entity<RMCProjectileAccuracyComponent> projectile, EntityUid target, RMCTargetZone aimed)
    {
        var seed = new SplitMix64(GetShotSeed(projectile, target)).Next();
        return _limbHealth.PickWeightedZone(target, seed, aimed);
    }

    // seeded off the same shot and target as the accuracy roll so client and server and the later hit all pick the same limb
    // the shot seed gets mixed first so where a shot lands has nothing to do with the roll
    private long GetShotSeed(Entity<RMCProjectileAccuracyComponent> projectile, EntityUid target)
    {
        var shot = new SplitMix64(projectile.Comp.GunSeed).Next();
        return shot ^ ((long) projectile.Comp.Tick << 32 | (uint) GetNetEntity(target).Id);
    }
}
