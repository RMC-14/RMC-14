using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Damage.ObstacleSlamming;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Line;
using Content.Shared._RMC14.Slow;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared._RMC14.Xenonids.Effects;
using Content.Shared._RMC14.Xenonids.Rotate;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Effects;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.ScissorCut;

namespace Content.Shared._RMC14.Xenonids.TailJab;

public sealed partial class XenoTailJabSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedRMCEmoteSystem _emote = default!;
    [Dependency] private SharedColorFlashEffectSystem _flash = default!;
    [Dependency] private LineSystem _line = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private SharedRMCMeleeWeaponSystem _rmcMelee = default!;
    [Dependency] private RMCObstacleSlammingSystem _rmcObstacleSlamming = default!;
    [Dependency] private RMCSlowSystem _rmcSlow = default!;
    [Dependency] private XenoRotateSystem _rotate = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private XenoEffectSystem _xenoEffect = default!;

    private const string WindowBonusDamageType = "Structural";
    private const int WindowDamageBonus = 100;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenoTailJabComponent, XenoTailJabActionEvent>(OnXenoImpaleAction);
    }

    private void OnXenoImpaleAction(Entity<XenoTailJabComponent> xeno, ref XenoTailJabActionEvent args)
    {
        if (args.Handled)
            return;

        if (!_rmcActions.TryUseAction(args))
            return;

        args.Handled = true;

        var target = args.Target;

        var xenoCoords = _transform.GetMoverCoordinates(xeno);
        var targetCoords = _transform.GetMoverCoordinates(target);
        var tiles = _line.DrawLine(xenoCoords, targetCoords, TimeSpan.Zero, null, out _, hitBlocker: true, ignoreBarricades: true);
        _xenoEffect.SpawnLine(xeno, tiles, xeno.Comp.TelegraphEffect, xeno.Comp.TelegraphTip);

        //TODO RMC14 targets chest
        var damage = new DamageSpecifier(xeno.Comp.Damage);
        var ev = new RMCGetTailStabBonusDamageEvent(new DamageSpecifier(), ref xeno.Comp.BonusDamageMult);
        RaiseLocalEvent(xeno, ref ev);
        damage += ev.Damage;

        if (HasComp<DestroyOnXenoPierceScissorComponent>(target))
            damage.DamageDict.TryAdd(WindowBonusDamageType, WindowDamageBonus);

        var damageTaken = _damage.TryChangeDamage(target, _xeno.TryApplyXenoSlashDamageMultiplier(target, damage), origin: xeno, tool: xeno);
        if (damageTaken?.GetTotal() > FixedPoint2.Zero)
        {
            var filter = Filter.Pvs(target, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == xeno.Owner);
            _flash.RaiseEffect(Color.Red, new List<EntityUid> { target }, filter);
        }

        _rmcMelee.DoLunge(xeno, target);
        _rmcSlow.TrySlowdown(target, xeno.Comp.SlowdownTime);
        _rmcObstacleSlamming.ApplyBonuses(target, xeno.Comp.WallSlamStunTime, xeno.Comp.WallSlamSlowdownTime);

        var origin = _transform.GetMapCoordinates(xeno);
        _size.KnockBack(target, origin, xeno.Comp.ThrowRange, xeno.Comp.ThrowRange); // throw slightly for wall slam behaviour

        var direction = _transform.GetWorldRotation(xeno).GetDir();
        var angle = direction.ToAngle() - Angle.FromDegrees(180);
        _rotate.RotateXeno(xeno, angle.GetDir());

        if (_net.IsClient)
            return;

        _audio.PlayPvs(xeno.Comp.Sound, xeno);
        _emote.TryEmoteWithChat(xeno, xeno.Comp.Emote, cooldown: xeno.Comp.EmoteCooldown);
        SpawnAttachedTo(xeno.Comp.AttackEffect, target.ToCoordinates());
    }
}
