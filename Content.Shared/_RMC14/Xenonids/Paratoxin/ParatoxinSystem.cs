using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Aura;
using Content.Shared._RMC14.Explosion;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared._RMC14.Xenonids.Paratoxin.ParatoxinSlashes;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Rejuvenate;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Paratoxin;

public sealed partial class ParatoxinSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private CMArmorSystem _armor = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedAuraSystem _aura = default!;

    private readonly EntProtoId<SkillDefinitionComponent> ResistSkill = "RMCSkillEndurance";

    private const int ResistLevel = 5;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ParatoxinAffectedComponent, MobStateChangedEvent>(OnParatoxinMobStateChanged);
        SubscribeLocalEvent<ParatoxinAffectedComponent, ComponentShutdown>(OnParatoxinRemoved);
        SubscribeLocalEvent<ParatoxinAffectedComponent, RejuvenateEvent>(OnParatoxinRejuvenate);

        SubscribeLocalEvent<ParatoxinOnHitComponent, ProjectileHitEvent>(OnParatoxinOnHit, after: [typeof(CMClusterGrenadeSystem)]);

        SubscribeLocalEvent<ParatoxinCoatedSlashesComponent, MeleeHitEvent>(OnParatoxinSlashesHit);
        SubscribeLocalEvent<ParatoxinCoatedSlashesComponent, ComponentShutdown>(OnParatoxinSlashesExpire);
        SubscribeLocalEvent<ParatoxinCoatedSlashesComponent, RMCMeleeUserGetAnimationEvent>(OnParatoxinSlashesGetAnimation);
        SubscribeLocalEvent<ParatoxinCoatedSlashesComponent, RMCGetTailStabEffectEvent>(OnParatoxinSlashesGetTailStabEffect);

        SubscribeLocalEvent<CatalyticTailStabComponent, XenoAfterTailStabEvent>(OnCatalyticTailStab);

        SubscribeLocalEvent<CatalyticBuffComponent, CMGetArmorEvent>(OnCatalyticBuffGetArmor);
        SubscribeLocalEvent<CatalyticBuffComponent, RefreshMovementSpeedModifiersEvent>(OnCatalyticBuffRefreshSpeed);
    }

    private void OnParatoxinMobStateChanged(Entity<ParatoxinAffectedComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            RemCompDeferred<ParatoxinAffectedComponent>(ent);
    }

    private void OnParatoxinRemoved(Entity<ParatoxinAffectedComponent> ent, ref ComponentShutdown args)
    {
        if (_timing.ApplyingState)
            return;

        _appearance.SetData(ent, ParatoxinVisuals.Stacks, 0);
    }

    private void OnParatoxinRejuvenate(Entity<ParatoxinAffectedComponent> ent, ref RejuvenateEvent args)
    {
        RemCompDeferred<ParatoxinAffectedComponent>(ent);
    }

    private void OnParatoxinOnHit(Entity<ParatoxinOnHitComponent> spit, ref ProjectileHitEvent args)
    {
        TryChangeStacks(args.Target, args.Shooter, spit.Comp.StacksToApply, popup: spit.Comp.ShowPopup);

        RaiseLocalEvent(new ParatoxinApplicationEvent(spit, args.Target, spit.Comp.StacksToApply));
    }

    private void OnParatoxinSlashesHit(Entity<ParatoxinCoatedSlashesComponent> xeno, ref MeleeHitEvent args)
    {
        foreach (var hit in args.HitEntities)
        {
            if (!_xeno.CanAbilityAttackTarget(xeno, hit))
                continue;

            if (!TryChangeStacks(hit, xeno, xeno.Comp.StacksPerSlash, popup: true))
                continue;

            if (--xeno.Comp.NumberOfSlashes <= 0)
                RemCompDeferred<ParatoxinCoatedSlashesComponent>(xeno);

            Dirty(xeno);

            return;
        }
    }

    private void OnParatoxinSlashesExpire(Entity<ParatoxinCoatedSlashesComponent> xeno, ref ComponentShutdown args)
    {
        if (_timing.ApplyingState)
            return;

        foreach (var action in _rmcActions.GetActionsWithEvent<XenoParatoxinSlashActionEvent>(xeno))
        {
            _actions.SetToggled(action.AsNullable(), false);
        }
    }

    private void OnParatoxinSlashesGetAnimation(Entity<ParatoxinCoatedSlashesComponent> xeno, ref RMCMeleeUserGetAnimationEvent args)
    {
        if (xeno.Comp.NumberOfSlashes > 0 && args.Target is { } target && _xeno.CanAbilityAttackTarget(xeno, target))
            args.Animation = xeno.Comp.SlashEffect;
    }

    private void OnParatoxinSlashesGetTailStabEffect(Entity<ParatoxinCoatedSlashesComponent> xeno, ref RMCGetTailStabEffectEvent args)
    {
        if (!(xeno.Comp.NumberOfSlashes > 0) || !_xeno.CanAbilityAttackTarget(xeno, args.Target))
            return;

        args.Effect = xeno.Comp.TailEffect;
        args.Tail = xeno.Comp.TailTelegraph;
    }

    private void OnCatalyticTailStab(Entity<CatalyticTailStabComponent> xeno, ref XenoAfterTailStabEvent args)
    {
        var stacks = GetStacks(args.Hit);
        if (stacks == 0)
            return;

        _damage.TryChangeDamage(args.Hit, xeno.Comp.DamagePerStack * stacks, origin: xeno, tool: xeno);

        if (stacks >= xeno.Comp.MinStacksToBuff)
        {
            var buff = EnsureComp<CatalyticBuffComponent>(xeno);
            buff.Armor = xeno.Comp.ArmorGain;
            buff.SpeedMultiplier = xeno.Comp.SpeedMultiplier;
            buff.ExpiresAt = _timing.CurTime + xeno.Comp.BuffDuration;
            Dirty(xeno, buff);

            _armor.UpdateArmorValue(xeno.Owner);
            _speed.RefreshMovementSpeedModifiers(xeno);
            _popup.PopupClient(Loc.GetString("rmc-xeno-catalytic-tail-stab-buff"), xeno, xeno, PopupType.Medium);
            _aura.GiveAura(xeno, xeno.Comp.BuffColor, xeno.Comp.BuffDuration, 1);
        }

        TryChangeStacks(args.Hit, xeno, (int)-(stacks * xeno.Comp.ProportialStacksToRemoveMultiplier));
    }

    private void OnCatalyticBuffGetArmor(Entity<CatalyticBuffComponent> xeno, ref CMGetArmorEvent args)
    {
        if (!xeno.Comp.Running)
            return;

        args.XenoArmor += xeno.Comp.Armor;
    }

    private void OnCatalyticBuffRefreshSpeed(Entity<CatalyticBuffComponent> xeno, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (!xeno.Comp.Running)
            return;

        args.ModifySpeed(xeno.Comp.SpeedMultiplier, xeno.Comp.SpeedMultiplier);
    }

    public int GetStacks(EntityUid uid)
    {
        if (!TryComp<ParatoxinAffectedComponent>(uid, out var paratoxin))
            return 0;

        return paratoxin.Stacks;
    }

    public bool TryChangeStacks(EntityUid uid, EntityUid? source, int amount, TimeSpan? time = null, bool useGraceTime = true, bool popup = false)
    {
        if ((amount <= 0 && !HasComp<ParatoxinAffectedComponent>(uid)) || !HasComp<MarineComponent>(uid))
            return false;

        time ??= _timing.CurTime;

        if (HasComp<SynthComponent>(uid) || HasComp<XenoComponent>(uid) || _skills.HasSkill(uid, ResistSkill, ResistLevel))
        {
            if (popup && source != null)
            {
                var immuneMsg = Loc.GetString("cm-xeno-paralyzing-slash-immune", ("target", Identity.Name(uid, EntityManager, source)));
                _popup.PopupClient(immuneMsg, uid, source.Value, PopupType.SmallCaution);
            }
            return false;
        }

        if (!EnsureComp<ParatoxinAffectedComponent>(uid, out var paratoxin))
            paratoxin.NextEffectTime = time.Value + paratoxin.EffectEvery;

        paratoxin.Stacks = Math.Min(paratoxin.Stacks + amount, paratoxin.MaxStacks);
        paratoxin.NextDecrementTime = time.Value + (useGraceTime ? paratoxin.DecrementGraceTime : paratoxin.DecrementEvery);
        Dirty(uid, paratoxin);

        if (paratoxin.Stacks <= 0)
        {
            RemCompDeferred<ParatoxinAffectedComponent>(uid);
            return true;
        }

        _appearance.SetData(uid, ParatoxinVisuals.Stacks, paratoxin.Stacks);

        return true;
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;

        // Buff runs on client for movement prediction reasons
        var queryBuff = EntityQueryEnumerator<CatalyticBuffComponent>();
        while (queryBuff.MoveNext(out var uid, out var buff))
        {
            if (!buff.Running || time < buff.ExpiresAt)
                continue;

            RemCompDeferred<CatalyticBuffComponent>(uid);
            _armor.UpdateArmorValue(uid);
            _speed.RefreshMovementSpeedModifiers(uid);
            _popup.PopupClient(Loc.GetString("rmc-xeno-catalytic-tail-stab-buff-expire"), uid, uid, PopupType.SmallCaution);
        }

        // Damage runs on server only, but has to run before shared predicted code that decrements stacks.
        if (_net.IsServer)
        {
            var queryDamage = EntityQueryEnumerator<ParatoxinAffectedComponent, DamageableComponent>();
            while (queryDamage.MoveNext(out var uid, out var paratoxin, out var damage))
            {
                if (!paratoxin.Running || time < paratoxin.NextEffectTime)
                    continue;

                if (!damage.DamagePerGroup.TryGetValue(paratoxin.DamageGroup, out var oxy))
                    continue;

                var max = paratoxin.MaxDamageBase + (float)paratoxin.Stacks / paratoxin.MaxStacks * paratoxin.MaxDamageBonus;

                if (oxy < max && _proto.TryIndex(paratoxin.DamageType, out var damageType))
                {
                    var damageAmount = FixedPoint2.Min(max - oxy, paratoxin.DamagePerStack * paratoxin.Stacks, paratoxin.MaxDamagePerEffect);

                    var doDamage = new DamageSpecifier(damageType, damageAmount);

                    _damage.TryChangeDamage(uid, doDamage, true);
                }

                paratoxin.NextEffectTime = time + paratoxin.EffectEvery;
                Dirty(uid, paratoxin);
            }
        }

        var query = EntityQueryEnumerator<ParatoxinAffectedComponent>();
        while (query.MoveNext(out var uid, out var paratoxin))
        {
            if (!paratoxin.Running || time < paratoxin.NextDecrementTime)
                continue;

            TryChangeStacks(uid, null, -1, time, false);
        }

        var querySlashes = EntityQueryEnumerator<ParatoxinCoatedSlashesComponent>();
        while (querySlashes.MoveNext(out var uid, out var slashes))
        {
            if (!slashes.Running || time < slashes.ExpiresAt)
                continue;

            RemCompDeferred<ParatoxinCoatedSlashesComponent>(uid);
            _popup.PopupClient(Loc.GetString("rmc-xeno-paratoxin-slashes-expire"), uid, uid, PopupType.SmallCaution);
        }
    }
}

public sealed class ParatoxinApplicationEvent(EntityUid shot, EntityUid target, int stacksToApply) : EntityEventArgs
{
    public readonly EntityUid Shot = shot;
    public readonly EntityUid Target = target;
    public readonly int StacksToApply = stacksToApply;
}
