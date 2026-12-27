using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Slow;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Effects;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.Actions;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Effects;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared._RMC14.Xenonids.Stomp;

public sealed partial class XenoStompSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private XenoEffectSystem _xenoEffect = default!;
    [Dependency] private XenoPlasmaSystem _xenoPlasma = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private RMCSlowSystem _slow = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenoStompComponent, XenoStompActionEvent>(OnXenoStompAction);
        SubscribeLocalEvent<XenoStompComponent, XenoStompDoAfterEvent>(OnXenoStompDoAfter);
    }

    private readonly HashSet<Entity<MobStateComponent>> _receivers = new();

    private void OnXenoStompAction(Entity<XenoStompComponent> xeno, ref XenoStompActionEvent args)
    {
        var attemptEv = new XenoStompAttemptEvent();
        RaiseLocalEvent(xeno, ref attemptEv);

        if (attemptEv.Cancelled)
            return;

        if (_mobState.IsDead(xeno))
            return;

        if (!_xenoPlasma.HasPlasmaPopup(xeno.Owner, xeno.Comp.PlasmaCost))
            return;

        args.Handled = true;
        var ev = new XenoStompDoAfterEvent();
        var doAfter = new DoAfterArgs(EntityManager, xeno, xeno.Comp.Delay, ev, xeno)
        {
            BreakOnMove = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnXenoStompDoAfter(Entity<XenoStompComponent> xeno, ref XenoStompDoAfterEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (args.Cancelled)
        {
            foreach (var action in _rmcActions.GetActionsWithEvent<XenoStompActionEvent>(xeno))
            {
                _actions.ClearCooldown(action.AsNullable());
            }

            return;
        }

        if (!_xenoPlasma.TryRemovePlasmaPopup(xeno.Owner, xeno.Comp.PlasmaCost))
            return;

        if (!TryComp(xeno, out TransformComponent? xform))
            return;

        _receivers.Clear();
        _entityLookup.GetEntitiesInRange(xform.Coordinates, xeno.Comp.Range, _receivers);

        if (_net.IsServer)
            _audio.PlayPvs(xeno.Comp.Sound, xeno);

        if (xeno.Comp.TelegraphEmblem is { } emblem)
        {
            var area = _xenoEffect.GetCircleArea(xeno, xeno.Comp.Range);
            _xenoEffect.SpawnCircle(xeno, emblem, xeno.Comp.TelegraphCircle, xeno.Comp.Range);
            _xenoEffect.SpawnScattered(xeno, area, xeno.Comp.Smoke, xeno.Comp.MinSmoke, xeno.Comp.MaxSmoke);
        }

        foreach (var receiver in _receivers)
        {
            if (!_xeno.CanAbilityAttackTarget(xeno, receiver))
                continue;

            if (xeno.Comp.SlowBigInsteadOfStun && _size.TryGetSize(receiver, out var size) && size >= RMCSizes.Big)
                _slow.TrySlowdown(receiver, xeno.Comp.DebuffsHurtXenosMore ? _xeno.TryApplyXenoDebuffMultiplier(receiver, xeno.Comp.ParalyzeTime)
                    : xeno.Comp.ParalyzeTime, true);
            else if (!xeno.Comp.ParalyzeUnderOnly)
                _stun.TryParalyze(receiver, xeno.Comp.DebuffsHurtXenosMore ? _xeno.TryApplyXenoDebuffMultiplier(receiver, xeno.Comp.ParalyzeTime)
                    : xeno.Comp.ParalyzeTime, true);

            if (xeno.Comp.Slows)
                _slow.TrySuperSlowdown(receiver, xeno.Comp.SlowTime, true);

            if (xform.Coordinates.TryDistance(EntityManager, receiver.Owner.ToCoordinates(), out var distance) && distance <= xeno.Comp.ShortRange)
            {
                if (!_standing.IsDown(receiver) && !HasComp<XenoRestingComponent>(receiver))
                    continue;

                var damage = _damageable.TryChangeDamage(receiver, _xeno.TryApplyXenoSlashDamageMultiplier(receiver, xeno.Comp.Damage), origin: xeno, tool: xeno);
                if (damage?.GetTotal() > FixedPoint2.Zero)
                {
                    var filter = Filter.Pvs(receiver, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == xeno.Owner);
                    _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { receiver }, filter);
                }

                if (xeno.Comp.ParalyzeUnderOnly && _size.TryGetSize(receiver, out size) && size < RMCSizes.Big)
                    _stun.TryParalyze(receiver, xeno.Comp.DebuffsHurtXenosMore ? _xeno.TryApplyXenoDebuffMultiplier(receiver, xeno.Comp.ParalyzeTime)
                    : xeno.Comp.ParalyzeTime, true);
            }
        }
    }
}
