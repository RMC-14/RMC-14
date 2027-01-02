using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Slow;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared._RMC14.Xenonids.Effects;
using Content.Shared._RMC14.Xenonids.Heal;
using Content.Shared._RMC14.Xenonids.Rage;
using Content.Shared.Damage;
using Content.Shared.Effects;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Fling;

public sealed partial class XenoFlingSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;
    [Dependency] private RMCSlowSystem _rmcSlow = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private XenoEffectSystem _xenoEffect = default!;
    [Dependency] private SharedRMCMeleeWeaponSystem _rmcMelee = default!;
    [Dependency] private SharedRMCDamageableSystem _rmcDamageable = default!;
    [Dependency] private SharedXenoHealSystem _xenoHeal = default!;
    [Dependency] private XenoRageSystem _rage = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private RMCDazedSystem _daze = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoFlingComponent, XenoFlingActionEvent>(OnXenoFlingAction);
    }

    private void OnXenoFlingAction(Entity<XenoFlingComponent> xeno, ref XenoFlingActionEvent args)
    {
        if (!_xeno.CanAbilityAttackTarget(xeno, args.Target))
            return;

        if (args.Handled)
            return;

        var attempt = new XenoFlingAttemptEvent();
        RaiseLocalEvent(xeno, ref attempt);

        if (attempt.Cancelled)
            return;

        if (_size.TryGetSize(args.Target, out var size) && size >= RMCSizes.Big)
        {
            _popup.PopupClient(Loc.GetString("rmc-xeno-fling-too-big", ("target", args.Target)), xeno, xeno, PopupType.MediumCaution);
            return;
        }

        if (_net.IsServer)
        {
            args.Handled = true;
            _audio.PlayPvs(xeno.Comp.Sound, xeno);
        }

        var rage = _rage.GetRage(xeno.Owner);
        var throwRange = GetThrowRange(xeno);

        var targetId = args.Target;
        _rmcPulling.TryStopAllPullsFromAndOn(targetId);

        var damage = _damageable.TryChangeDamage(targetId, _xeno.TryApplyXenoSlashDamageMultiplier(targetId, xeno.Comp.Damage), origin: xeno, tool: xeno);
        if (damage?.GetTotal() > FixedPoint2.Zero)
        {
            var filter = Filter.Pvs(targetId, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == xeno.Owner);
            _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { targetId }, filter);
        }

        var healAmount = xeno.Comp.HealAmount;
        var daze = false;

        if (rage >= 2)
        {
            healAmount += xeno.Comp.EnragedHealAmount;
            daze = true;
        }

        _rmcDamageable.DoLethalDamage(targetId, origin: xeno);

        var origin = _transform.GetMapCoordinates(xeno);

        _rmcMelee.DoLunge(xeno, targetId);
        _xenoHeal.CreateHealStacks(xeno, healAmount, xeno.Comp.HealDelay, 1, xeno.Comp.HealDelay);

        _xenoEffect.SpawnAttached(xeno, targetId, xeno.Comp.Effect);

        if (!_net.IsServer)
            return;

        _rmcSlow.TrySlowdown(targetId, xeno.Comp.SlowTime);
        _stun.TryParalyze(targetId, _xeno.TryApplyXenoDebuffMultiplier(targetId, xeno.Comp.ParalyzeTime), true);

        if (daze)
            _daze.TryDaze(targetId, xeno.Comp.DazeTime, false);

        _size.KnockBack(targetId, origin, throwRange, throwRange, xeno.Comp.ThrowSpeed);
    }

    public float GetThrowRange(Entity<XenoFlingComponent> xeno)
    {
        return _rage.GetRage(xeno.Owner) >= 2
            ? xeno.Comp.Range + xeno.Comp.EnragedRange
            : xeno.Comp.Range;
    }
}
