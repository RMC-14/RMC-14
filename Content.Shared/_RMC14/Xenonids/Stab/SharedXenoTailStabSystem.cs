using Content.Shared._RMC14.Barricade;
using Content.Shared._RMC14.CameraShake;
using Content.Shared._RMC14.Fishing;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Effects;
using Content.Shared._RMC14.Xenonids.GasToggle;
using Content.Shared._RMC14.Xenonids.Neurotoxin;
using Content.Shared._RMC14.Xenonids.Rotate;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Effects;
using Content.Shared.Fishing;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using System.Numerics;

namespace Content.Shared._RMC14.Xenonids.Stab;

public abstract partial class SharedXenoTailStabSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedDirectionalAttackBlockSystem _directionBlock = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private XenoEffectSystem _xenoEffect = default!;
    [Dependency] private XenoRotateSystem _rotate = default!;
    [Dependency] private RMCDazedSystem _daze = default!;
    [Dependency] private RMCCameraShakeSystem _cameraShake = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;
    [Dependency] private SharedRMCFishingSystem _fishing = default!;

    protected Box2Rotated LastTailAttack;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenoTailStabComponent, XenoTailStabEvent>(OnXenoTailStab);
        SubscribeLocalEvent<XenoTailStabComponent, XenoGasToggleActionEvent>(OnXenoGasToggle);
    }

    private void OnXenoGasToggle(Entity<XenoTailStabComponent> stab, ref XenoGasToggleActionEvent args)
    {
        if (!stab.Comp.Toggle)
            return;

        stab.Comp.InjectNeuro = !stab.Comp.InjectNeuro;
        Dirty(stab);
    }


    private void OnXenoTailStab(Entity<XenoTailStabComponent> stab, ref XenoTailStabEvent args)
    {
        if (!_actionBlocker.CanAttack(stab) ||
            !TryComp(stab, out TransformComponent? transform))
        {
            return;
        }

        var userCoords = _transform.GetMapCoordinates(stab, transform);
        if (userCoords.MapId == MapId.Nullspace)
            return;

        var targetCoords = _transform.ToMapCoordinates(args.Target);
        if (userCoords.MapId != targetCoords.MapId)
            return;

        if (TryComp(stab, out MeleeWeaponComponent? melee))
        {
            if (_timing.CurTime < melee.NextAttack)
                return;

            melee.NextAttack = _timing.CurTime + TimeSpan.FromSeconds(1);
            Dirty(stab, melee);
        }

        var stabStats = GetStats(stab, args.UseAltTailStab);

        // TODO RMC14 sounds
        // TODO RMC14 lag compensation
        var damaged = false;
        var damage = new DamageSpecifier(stabStats.TailDamage);

        EntityUid? fishingCatch = null;

        var eve = new RMCGetTailStabBonusDamageEvent(new DamageSpecifier(), ref stab.Comp.BonusDamageMult);
        RaiseLocalEvent(stab, ref eve);
        damage += eve.Damage;
        if (args.Entity == null || !CanHit(stab, args.Entity.Value, stabStats))
        {
            var missEvent = new MeleeHitEvent(new List<EntityUid>(), stab, stab, damage, null);
            RaiseLocalEvent(stab, missEvent);

            if (stabStats.ShowTail)
                _xenoEffect.SpawnTail(stab, GetMissEnd(stab, userCoords, targetCoords), GetTail(stab));

            if (TryComp<XenoFishingComponent>(stab, out var fisher))
                _fishing.DoXenoFish((stab.Owner, fisher), args.Target, out fishingCatch);

            foreach (var action in _actions.GetActions(stab))
            {
                if (TryComp(action, out XenoTailStabActionComponent? actionComp))
                    _actions.SetCooldown(action.AsNullable(), actionComp.MissCooldown);
            }
        }
        else
        {
            args.Handled = true;

            var hit = args.Entity.Value;
            var effects = GetEffects(stab, hit, stabStats);

            var hitEvent = new MeleeHitEvent(new List<EntityUid>{hit}, stab, stab, damage, null);
            RaiseLocalEvent(stab, hitEvent);

            if (!hitEvent.Handled)
            {
                _interaction.DoContactInteraction(stab, stab);
                _interaction.DoContactInteraction(stab, hit);

                foreach (var target in GetTargetsInPath(stab, hit))
                {
                    if (!_directionBlock.IsAttackBlocked(stab, target))
                        continue;

                    hit = target;
                    break;
                }

                var filter = Filter.Pvs(transform.Coordinates, entityMan: EntityManager).RemoveWhereAttachedEntity(o => o == stab.Owner);

                var attackedEv = new AttackedEvent(stab, stab, args.Target);
                RaiseLocalEvent(hit, attackedEv);

                var modifiedDamage = DamageSpecifier.ApplyModifierSets(damage + hitEvent.BonusDamage + attackedEv.BonusDamage, hitEvent.ModifiersList);
                var change = _damageable.TryChangeDamage(hit, _xeno.TryApplyXenoSlashDamageMultiplier(hit, modifiedDamage), origin: stab , tool: stab, armorPiercing: stabStats.ArmorPiercing);

                if (change?.GetTotal() > FixedPoint2.Zero)
                {
                    damaged = true;
                    _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { hit }, filter);
                }

                var (hitEffect, tailEffect) = hit == args.Entity.Value || _xeno.CanAbilityAttackTarget(stab, hit)
                    ? (effects.Effect, effects.Tail)
                    : (stabStats.HitAnimationId, GetTail(stab));

                if (stabStats.ShowTail)
                    _xenoEffect.SpawnTail(stab, _transform.GetMapCoordinates(hit), tailEffect);

                _xenoEffect.SpawnAttached(stab, hit, hitEffect);

                if (_net.IsServer)
                {
                    if (_size.TryGetSize(stab, out var size))
                    {
                        if (size >= RMCSizes.Big)
                            _daze.TryDaze(hit, stabStats.BigDazeTime, true);
                        else if (size == RMCSizes.Xeno)
                            _daze.TryDaze(hit, stabStats.DazeTime, true);
                    }
                }

                _cameraShake.ShakeCamera(hit, 2, 1);

                if (!HasComp<XenoComponent>(hit))
                {
                    if (stab.Comp.InjectNeuro &&
                        TryComp<NeurotoxinInjectorComponent>(stab, out var neuroTox))
                    {


                        if (!EnsureComp<NeurotoxinComponent>(hit, out var neuro))
                        {
                            neuro.LastMessage = _timing.CurTime;
                            neuro.LastAccentTime = _timing.CurTime;
                            neuro.LastStumbleTime = _timing.CurTime;
                        }
                        neuro.NeurotoxinAmount += neuroTox.NeuroPerSecond;
                        neuro.ToxinDamage = neuroTox.ToxinDamage;
                        neuro.OxygenDamage = neuroTox.OxygenDamage;
                        neuro.CoughDamage = neuroTox.CoughDamage;
                    }
                    else if (stab.Comp.Inject != null &&
                             _solutionContainer.TryGetInjectableSolution(hit, out var solutionEnt, out _))
                    {
                        var total = FixedPoint2.Zero;
                        foreach (var amount in stab.Comp.Inject.Values)
                        {
                            total += amount;
                        }

                        var available = solutionEnt.Value.Comp.Solution.AvailableVolume;
                        if (available < total)
                        {
                            _solutionContainer.SplitSolution(solutionEnt.Value, total - available);
                        }

                        foreach (var (reagent, amount) in stab.Comp.Inject)
                        {
                            _solutionContainer.TryAddReagent(solutionEnt.Value, reagent, amount);
                        }
                    }
                }

                var hitName = Identity.Name(hit, EntityManager, stab);
                var msg = Loc.GetString("rmc-xeno-tail-stab-self", ("target", hitName));
                if (_net.IsServer)
                    _popup.PopupEntity(msg, stab, stab);

                var userName = Identity.Name(stab, EntityManager, hit);
                msg = Loc.GetString("rmc-xeno-tail-stab-target", ("user", userName));
                _popup.PopupEntity(msg, stab, hit, PopupType.MediumCaution);

                var othersFilter = Filter.PvsExcept(stab).RemovePlayerByAttachedEntity(hit);
                foreach (var other in othersFilter.Recipients)
                {
                    if (other.AttachedEntity is not { } otherEnt)
                        continue;

                    userName = Identity.Name(stab, EntityManager, otherEnt);
                    hitName = Identity.Name(hit, EntityManager, otherEnt);
                    msg = Loc.GetString("rmc-xeno-tail-stab-others", ("user", userName), ("target", hitName));
                    _popup.PopupEntity(msg, stab, othersFilter, true, PopupType.SmallCaution);
                }

                var afterEv = new XenoAfterTailStabEvent(hit);
                RaiseLocalEvent(stab, ref afterEv);
            }
        }

        if (args.Entity != null && !TerminatingOrDeleted(args.Entity))
            _rotate.RotateAwayFrom(stab, args.Entity.Value);

        if (_net.IsServer)
        {
            var hit = (args.Entity != null && damaged && !TerminatingOrDeleted(args.Entity) && args.Entity != stab) || fishingCatch != null;
            var sound = hit ? stabStats.SoundHit : stab.Comp.SoundMiss;
            _audio.PlayPvs(sound, stab);
        }

        var attackEv = new MeleeAttackEvent(stab);
        RaiseLocalEvent(stab, ref attackEv);
    }

    public EntProtoId GetTail(Entity<XenoTailStabComponent> stab)
    {
        return stab.Comp.InjectNeuro && stab.Comp.NeuroTelegraphEffect is { } neuro
            ? neuro
            : stab.Comp.TelegraphEffect;
    }

    public RMCGetTailStabEffectEvent GetEffects(Entity<XenoTailStabComponent> stab, EntityUid target, TailStabStats stats)
    {
        var ev = new RMCGetTailStabEffectEvent(target, stats.HitAnimationId, GetTail(stab));
        RaiseLocalEvent(stab, ref ev);
        return ev;
    }

    public MapCoordinates GetMissEnd(Entity<XenoTailStabComponent> stab, MapCoordinates origin, MapCoordinates target)
    {
        var delta = target.Position - origin.Position;
        if (delta.LengthSquared() <= 0f)
            return origin;

        var distance = _interaction.UnobstructedDistance(origin, target, predicate: e => e == stab.Owner);
        distance = Math.Min(distance, stab.Comp.TailRange.Float());
        return origin.Offset(delta.Normalized() * distance);
    }

    public TailStabStats GetStats(Entity<XenoTailStabComponent> stab, bool useAlt)
    {
        return useAlt && TryComp(stab, out XenoAltTailStabComponent? alt)
            ? new TailStabStats(alt)
            : new TailStabStats(stab.Comp);
    }

    public bool CanHit(Entity<XenoTailStabComponent> stab, EntityUid target, TailStabStats stats)
    {
        return !TerminatingOrDeleted(target) &&
               _xeno.CanAbilityAttackTarget(stab, target, !stats.HitMobsOnly);
    }

    private HashSet<EntityUid> GetTargetsInPath(Entity<XenoTailStabComponent> stab, EntityUid target)
    {
        var targetPosition = _transform.GetMoverCoordinates(target).Position;
        var userPosition = _transform.GetMoverCoordinates(stab).Position;
        var angle = (targetPosition - userPosition).ToWorldAngle();
        return _melee.ArcRayCast(userPosition, angle, 0, stab.Comp.TailRange.Float(), _transform.GetMapId(stab.Owner), stab);
    }

    protected virtual void DoLunge(Entity<XenoTailStabComponent, TransformComponent> user, Vector2 localPos, EntProtoId animationId)
    {
    }

    //Ideally tail stab stuff would be in the action event
    //But this would make it so every caste needs their own action
    //So for now this exists

    public struct TailStabStats
    {
        public EntProtoId HitAnimationId;

        public DamageSpecifier TailDamage;

        public SoundSpecifier SoundHit;

        public TimeSpan DazeTime;

        public TimeSpan BigDazeTime;

        public int ArmorPiercing;

        public bool HitMobsOnly;

        public bool ShowTail;

        public TailStabStats(XenoTailStabComponent stab)
        {
            HitAnimationId = stab.HitAnimationId;
            TailDamage = stab.TailDamage;
            SoundHit = stab.SoundHit;
            DazeTime = stab.DazeTime;
            BigDazeTime = stab.BigDazeTime;
            ArmorPiercing = stab.ArmorPiercing;
            HitMobsOnly = stab.HitMobsOnly;
            ShowTail = stab.ShowTail;
        }

        public TailStabStats(XenoAltTailStabComponent stab)
        {
            HitAnimationId = stab.HitAnimationId;
            TailDamage = stab.TailDamage;
            SoundHit = stab.SoundHit;
            DazeTime = stab.DazeTime;
            BigDazeTime = stab.BigDazeTime;
            ArmorPiercing = stab.ArmorPiercing;
            HitMobsOnly = stab.HitMobsOnly;
            ShowTail = stab.ShowTail;
        }
    }
}
