using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Line;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Shields;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared._RMC14.Xenonids.Effects;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Effects;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared._RMC14.Xenonids.Pierce;

public sealed partial class XenoPierceSystem : EntitySystem
{
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedRMCEmoteSystem _emote = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private VanguardShieldSystem _vanguard = default!;
    [Dependency] private SharedRMCMeleeWeaponSystem _rmcMelee = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private LineSystem _line = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private XenoEffectSystem _xenoEffect = default!;

    private readonly HashSet<Entity<MarineComponent>> _pierceEnts = new();
    private readonly List<EntityUid> _targets = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoPierceComponent, XenoPierceActionEvent>(OnXenoPierceAction);
    }

    private void OnXenoPierceAction(Entity<XenoPierceComponent> xeno, ref XenoPierceActionEvent args)
    {
        if (args.Handled)
            return;

        if (!_rmcActions.TryUseAction(args))
            return;

        if (_transform.GetGrid(args.Target) is not { } gridId || !HasComp<MapGridComponent>(gridId))
            return;

        if (!args.Target.TryDistance(EntityManager, _transform.GetMoverCoordinates(xeno), out _))
            return;

        var origin = _transform.GetMapCoordinates(xeno);
        if (!GetTargets(xeno, _transform.ToMapCoordinates(args.Target), _targets, out var tailEnd))
            return;

        args.Handled = true;

        var farthestHit = 0f;
        foreach (var ent in _targets)
        {
            var hitCoordinates = _transform.GetMapCoordinates(ent);
            var hitDistance = (hitCoordinates.Position - origin.Position).Length();
            if (hitDistance > farthestHit)
            {
                farthestHit = hitDistance;
                tailEnd = hitCoordinates;
            }

            var change = _damage.TryChangeDamage(ent, _xeno.TryApplyXenoSlashDamageMultiplier(ent, xeno.Comp.Damage), origin: xeno, armorPiercing: xeno.Comp.AP, tool: xeno);

            if (change?.GetTotal() > FixedPoint2.Zero)
            {
                var filter = Filter.Pvs(ent, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == xeno.Owner);
                _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { ent }, filter);
            }

            if (_net.IsServer)
                SpawnAttachedTo(xeno.Comp.AttackEffect, ent.ToCoordinates());
        }

        _xenoEffect.SpawnLine(xeno, tailEnd, xeno.Comp.TelegraphEffect, xeno.Comp.TelegraphTip, xeno.Comp.TelegraphShortTip);

        _emote.TryEmoteWithChat(xeno, xeno.Comp.Emote, cooldown: xeno.Comp.EmoteCooldown);

        if (_targets.Count > 0)
            _rmcMelee.DoLunge(xeno, _targets[0]);

        if (_net.IsServer)
            _audio.PlayPvs(xeno.Comp.Sound, xeno);

        if (_targets.Count >= xeno.Comp.RechargeTargetsRequired)
            _vanguard.RegenShield(xeno);
    }

    private bool GetTargets(Entity<XenoPierceComponent> xeno, MapCoordinates aim, List<EntityUid> targets, out MapCoordinates end)
    {
        targets.Clear();
        end = aim;

        var start = _transform.GetMapCoordinates(xeno);
        if (start.MapId != aim.MapId)
            return false;

        var range = xeno.Comp.Range.Float();
        var delta = aim.Position - start.Position;
        if (delta.Length() > range)
            aim = start.Offset(delta.Normalized() * range);

        var origin = _transform.GetMoverCoordinates(xeno);
        var target = _transform.ToCoordinates(origin.EntityId, aim);
        var tiles = _line.DrawLine(origin, target, TimeSpan.Zero, range, out var blocker, ignoreBarricades: true);
        if (tiles.Count == 0)
            return false;

        end = _xenoEffect.GetLineEnd(start, aim, tiles, blocker);
        foreach (var tile in tiles)
        {
            _pierceEnts.Clear();

            // This won't get hostile xenos but this also doesn't currently hit non marines in can ability attack target
            _lookup.GetEntitiesInRange(tile.Coordinates, 0.5f, _pierceEnts);

            foreach (var ent in _pierceEnts)
            {
                if (!_interaction.InRangeUnobstructed(tile.Coordinates, ent.Owner, range))
                    continue;

                if (!_xeno.CanAbilityAttackTarget(xeno, ent))
                    continue;

                if (targets.Contains(ent))
                    continue;

                targets.Add(ent);

                if (xeno.Comp.MaxTargets != null && targets.Count >= xeno.Comp.MaxTargets)
                    break;
            }
        }

        return true;
    }
}
