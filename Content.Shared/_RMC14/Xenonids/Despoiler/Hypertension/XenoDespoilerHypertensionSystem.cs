using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Projectile.Spit;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Hypertension;

public sealed class XenoDespoilerHypertensionSystem : EntitySystem
{
    [Dependency] private readonly XenoDespoilerHypertensionSystem _hyper = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedXenoHiveSystem _xenoHive = default!;
    [Dependency] private readonly XenoSpitSystem _xenoSpit = default!;

    private EntityQuery<XenoComponent> _xenoQuery;
    private EntityQuery<XenoDespoilerComponent> _despoilerQuery;
    private EntityQuery<XenoDespoilerHypertensionComponent> _hyperQuery;
    private EntityQuery<MarineComponent> _marineQuery;
    private EntityQuery<UserAcidedComponent> _userAcidedQuery;

    public override void Initialize()
    {
        _xenoQuery = GetEntityQuery<XenoComponent>();
        _despoilerQuery = GetEntityQuery<XenoDespoilerComponent>();
        _hyperQuery = GetEntityQuery<XenoDespoilerHypertensionComponent>();
        _marineQuery = GetEntityQuery<MarineComponent>();
        _userAcidedQuery = GetEntityQuery<UserAcidedComponent>();

        SubscribeLocalEvent<XenoDespoilerHypertensionComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<XenoDespoilerHypertensionComponent, GetMeleeDamageEvent>(OnGetMeleeDamage);
        SubscribeLocalEvent<XenoDespoilerHypertensionComponent, RMCGetTailStabBonusDamageEvent>(OnGetTailStabBonusDamage);
        SubscribeLocalEvent<XenoDespoilerHypertensionComponent, DamageChangedEvent>(OnDamageTaken);
    }

    private void OnGetMeleeDamage(Entity<XenoDespoilerHypertensionComponent> ent, ref GetMeleeDamageEvent args)
    {
        if (TryGetHyperBurn(ent, out var burn))
            args.Damage += burn;
    }

    private void OnGetTailStabBonusDamage(Entity<XenoDespoilerHypertensionComponent> ent, ref RMCGetTailStabBonusDamageEvent args)
    {
        if (TryGetHyperBurn(ent, out var burn))
            args.Damage += burn;
    }

    private void OnDamageTaken(Entity<XenoDespoilerHypertensionComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta)
            return;

        _hyper.AddPoints(ent, (float) delta.GetTotal() * ent.Comp.PointsPerDamageTaken);
    }

    private bool TryGetHyperBurn(Entity<XenoDespoilerHypertensionComponent, XenoDespoilerHypertensionComponent?> ent, [NotNullWhen(true)] out DamageSpecifier? burn)
    {
        burn = null!;
        if (!_hyperQuery.Resolve(ent, ref ent.Comp2, false) || ent.Comp2.Stacks <= 0)
            return false;

        var bonus = ent.Comp2.Stacks * ent.Comp2.BonusBurnPerStack;
        if (bonus <= 0)
            return false;

        burn = new DamageSpecifier
        {
            DamageDict =
            {
                [ent.Comp1.DamageType] = FixedPoint2.New(bonus),
            },
        };

        return true;
    }

    private void OnMeleeHit(Entity<XenoDespoilerHypertensionComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        if (!_xenoQuery.HasComp(ent) ||
            !_despoilerQuery.TryComp(ent, out var despoilerComp) ||
            !_hyperQuery.TryComp(ent, out var hyper))
        {
            return;
        }

        foreach (var hit in args.HitEntities)
        {
            if (hit == ent.Owner || _xenoHive.FromSameHiveOrAlly(ent.Owner, hit))
                continue;

            if (_mobState.IsDead(hit))
                return;

            if (hyper != null && hyper.Stacks >= ent.Comp.EnhanceStacksThreshold)
            {
                if (!_userAcidedQuery.HasComp(hit))
                    _xenoSpit.ApplyOrExtendAcid(hit, despoilerComp.Acid, despoilerComp.AcidDuration);

                if (_userAcidedQuery.TryComp(hit, out var acided))
                    _xenoSpit.ReduceNextMultiplierTime((hit, acided), TimeSpan.FromSeconds((hyper.Stacks - 2) * 5));
            }

            if (hyper != null && _marineQuery.HasComp(hit))
                _hyper.AddSlashPoints((ent, hyper));
        }
    }

    public void AddSlashPoints(Entity<XenoDespoilerHypertensionComponent> ent)
    {
        AddPoints(ent, ent.Comp.PointsPerSlash);
    }

    public void AddPoints(Entity<XenoDespoilerHypertensionComponent> ent, float amount)
    {
        if (amount <= 0)
            return;

        ent.Comp.Points += amount;
        ent.Comp.LastActivityAt = _timing.CurTime;

        while (ent.Comp.Points >= ent.Comp.PointsPerStack && ent.Comp.Stacks < ent.Comp.MaxStacks)
        {
            ent.Comp.Points -= ent.Comp.PointsPerStack;
            ent.Comp.Stacks++;
        }

        if (ent.Comp.Stacks >= ent.Comp.MaxStacks)
            ent.Comp.Points = 0;

        Dirty(ent);
    }

    public bool TrySpendStacks(Entity<XenoDespoilerHypertensionComponent> ent, int count)
    {
        if (ent.Comp.Stacks < count)
            return false;

        ent.Comp.Stacks -= count;
        Dirty(ent);
        return true;
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<XenoDespoilerHypertensionComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Stacks <= 0 && comp.Points <= 0)
                continue;

            if (now - comp.LastActivityAt < comp.DecayDelay)
                continue;

            comp.Points -= comp.DecayPerSecond * frameTime;
            while (comp.Points < 0 && comp.Stacks > 0)
            {
                comp.Stacks--;
                comp.Points += comp.PointsPerStack;
            }

            if (comp.Stacks <= 0 && comp.Points < 0)
                comp.Points = 0;

            Dirty(uid, comp);
        }
    }
}
