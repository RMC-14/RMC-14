using System.Numerics;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Stealth;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Cleave;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Construction.EggMorpher;
using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Crest;
using Content.Shared._RMC14.Xenonids.Despoiler.Catalyze;
using Content.Shared._RMC14.Xenonids.Despoiler.Embrace;
using Content.Shared._RMC14.Xenonids.Destroy;
using Content.Shared._RMC14.Xenonids.Dislocate;
using Content.Shared._RMC14.Xenonids.Eye;
using Content.Shared._RMC14.Xenonids.Fling;
using Content.Shared._RMC14.Xenonids.Headbutt;
using Content.Shared._RMC14.Xenonids.Heal;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Lunge;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Projectile.Parasite;
using Content.Shared._RMC14.Xenonids.Punch;
using Content.Shared._RMC14.Xenonids.Retrieve;
using Content.Shared._RMC14.Xenonids.Tumble;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed partial class XenoAbilityPreviewSystem
{
    [Dependency] private XenoCleaveSystem _cleave = default!;
    [Dependency] private XenoDespoilerCatalyzeSystem _catalyze = default!;
    [Dependency] private SharedXenoConstructionSystem _construction = default!;
    [Dependency] private SharedXenoDestroySystem _destroy = default!;
    [Dependency] private XenoDislocateSystem _dislocate = default!;
    [Dependency] private XenoDespoilerCausticEmbraceSystem _embrace = default!;
    [Dependency] private XenoFlingSystem _fling = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private XenoHeadbuttSystem _headbutt = default!;
    [Dependency] private SharedXenoHealSystem _heal = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private XenoLeapSystem _leap = default!;
    [Dependency] private XenoLungeSystem _lunge = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private QueenEyeSystem _queenEye = default!;
    [Dependency] private XenoRetrieveSystem _retrieve = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;
    [Dependency] private XenoTumbleSystem _tumble = default!;
    [Dependency] private TurfSystem _turf = default!;

    private readonly HashSet<Entity<XenoComponent>> _xenos = new();

    public readonly List<(Vector2 Center, float Radius)> Circles = new();
    public bool ValidLocation { get; private set; }

    private void UpdateDestroy(Entity<XenoDestroyComponent> xeno, MapCoordinates mouse)
    {
        if (!_turf.TryGetTileRef(GetCoordinates(mouse), out var tile))
            return;

        var target = _turf.GetTileCenter(tile.Value);
        ValidLocation = _destroy.CanReach(xeno, target) && _destroy.CanLandInArea(target);
    }

    private void UpdateExpandWeeds(EntityUid xeno, XenoExpandWeedsActionEvent ev, MapCoordinates mouse)
    {
        ValidLocation = _construction.CanExpandWeeds(xeno, GetCoordinates(mouse), out var existing, popup: false);
        var cost = existing == null ? ev.PlasmaCost : ev.SourcePlasmaCost;
        if (!_plasma.HasPlasmaPopup(xeno, cost, doPopup: false))
            Ready = false;
    }

    private void UpdateHeal(Entity<XenoHealComponent> xeno, MapCoordinates mouse)
    {
        var target = GetCoordinates(mouse);
        if (_queenEye.IsInQueenEye(xeno.Owner) && !_queenEye.CanSeeTarget(xeno.Owner, target))
        {
            Ready = false;
            return;
        }

        _targetColor = HealColor;
        _xenos.Clear();
        _lookup.GetEntitiesInRange(target, xeno.Comp.Radius, _xenos);
        foreach (var other in _xenos)
        {
            if (_heal.CanHeal(xeno, other, out _))
                _targets.Add(other);
        }
    }

    private void UpdateLunge(EntityUid xeno, EntityUid action, MapCoordinates mouse)
    {
        if (TryComp(action, out EntityTargetActionComponent? entityTarget) &&
            GetVisibleTarget(xeno, (action, entityTarget), mouse) is { } target &&
            _lunge.CanGrab(xeno, target))
        {
            _targets.Add(target);
        }
    }

    private void UpdateTumble(Entity<XenoTumbleComponent> xeno, MapCoordinates mouse)
    {
        if (_tumble.TryGetDirection(xeno, mouse, out var direction))
        {
            AddTumble(xeno, direction);
            return;
        }

        Ready = false;
        var (first, second) = _tumble.GetDirections(xeno);
        AddTumble(xeno, first);
        AddTumble(xeno, second);
    }

    private void AddTumble(Entity<XenoTumbleComponent> xeno, Direction towards)
    {
        var start = _transform.GetMapCoordinates(xeno);
        var direction = towards.ToVec();
        var data = new ThrowData(xeno.Comp.Range, XenoTumbleSystem.TumbleSpeed);
        var path = GetThrow(xeno, start, direction, data);
        path = StopAtMob(xeno, start, path, direction, uid => !_mobState.IsDead(uid), out var hit);
        Throws.Add(path);
        if (hit == null || !_xeno.CanAbilityAttackTarget(xeno, hit.Value))
            return;

        _targets.Add(hit.Value);
        AddKnockBack(path.End, hit.Value, new ThrowData(xeno.Comp.ImpactRange, 10f, Stuns: true, Slams: true, Substep: GetHitSubstep(data, path)));
    }

    private void UpdateFling(Entity<XenoFlingComponent> xeno, EntityUid target)
    {
        if (!_xeno.CanAbilityAttackTarget(xeno, target))
            return;

        _targets.Add(target);
        if (_size.TryGetSize(target, out var size) && size >= RMCSizes.Big)
        {
            Ready = false;
            return;
        }

        AddKnockBack(xeno, target, new ThrowData(_fling.GetThrowRange(xeno), xeno.Comp.ThrowSpeed, Stuns: true, Slams: true));
    }

    private void UpdatePunch(Entity<XenoPunchComponent> xeno, EntityUid target)
    {
        if (!_xeno.CanAbilityAttackTarget(xeno, target))
            return;

        _targets.Add(target);
        AddKnockBack(xeno, target, new ThrowData(xeno.Comp.Range, xeno.Comp.ThrowSpeed));
    }

    private void UpdateCleave(Entity<XenoCleaveComponent> xeno, EntityUid target, bool flings)
    {
        if (!_xeno.CanAbilityAttackTarget(xeno, target))
            return;

        _targets.Add(target);
        if (flings)
            AddKnockBack(xeno, target, new ThrowData(_cleave.GetFlingRange(xeno, target), 10f, Slams: true), ignoreSize: true);
    }

    private void UpdateDislocate(Entity<XenoDislocateComponent> xeno, EntityUid target)
    {
        _targets.Add(target);
        if (!_dislocate.IsDebuffed(target))
            AddKnockBack(xeno, target, new ThrowData(xeno.Comp.FlingRange, 10f));
    }

    private void UpdateHeadbutt(Entity<XenoHeadbuttComponent> xeno, EntityUid target)
    {
        if (!TryGetAim(xeno, _transform.GetMapCoordinates(target), out var start, out var direction, out _))
            return;

        if (TryComp(xeno, out XenoCrestComponent? crest) && crest.Lowered && !_interaction.InRangeUnobstructed(xeno.Owner, target))
            Ready = false;

        var data = new ThrowData(xeno.Comp.Range, 10f);
        var path = GetThrow(xeno, start, direction, data);
        path = StopAtMob(xeno, start, path, direction, uid => _xeno.CanAbilityAttackTarget(xeno, uid), out var hit);
        Throws.Add(path);
        if (hit == null)
            return;

        _targets.Add(hit.Value);
        AddKnockBack(
            path.End,
            hit.Value,
            new ThrowData(_headbutt.GetThrowRange(xeno), 10f, Slams: true, Substep: GetHitSubstep(data, path)),
            ignoreSize: true);
    }

    private float GetTargetRange(EntityUid xeno, EntityUid action, BaseActionEvent ev)
    {
        var range = CompOrNull<TargetActionComponent>(action)?.Range ?? 0f;
        if (ev is XenoHeadbuttActionEvent && TryComp(xeno, out XenoCrestComponent? crest) && crest.Lowered)
            range = Math.Min(range, SharedInteractionSystem.InteractionRange);

        return range + GetRadius(xeno);
    }

    private void UpdateRetrieve(Entity<XenoRetrieveComponent> xeno, Entity<EntityTargetActionComponent> action, XenoRetrieveActionEvent ev)
    {
        Ready = false;
        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId == MapId.Nullspace ||
            _rmcActions.GetActionTarget(xeno, action.Owner, mouse) is not { } target ||
            target == xeno.Owner ||
            !HasComp<XenoComponent>(target) ||
            !_hive.FromSameHive(xeno.Owner, target))
        {
            return;
        }

        Ready = IsReady(xeno, action, ev) &&
                _actions.ValidateEntityTarget(xeno, target, action) &&
                _retrieve.CanRetrieve(xeno, target, popup: false);

        _targetColor = HealColor;
        _targets.Add(target);
        Throws.Add(new ThrowPath(_transform.GetMapCoordinates(target).Position, _transform.GetMapCoordinates(xeno).Position, null));
    }

    private void UpdateThrowParasite(Entity<XenoParasiteThrowerComponent> xeno, MapCoordinates mouse)
    {
        if (_hands.GetActiveItem(xeno.Owner) is not { } held ||
            !HasComp<XenoParasiteComponent>(held) ||
            StoresParasites(xeno, GetCoordinates(mouse)) ||
            !TryGetAim(xeno, mouse, out var start, out var direction, out var distance))
        {
            return;
        }

        var range = Math.Min(distance, xeno.Comp.ParasiteThrowDistance);
        Throws.Add(GetThrow(held, start, direction, new ThrowData(range, 20f, true, Stuns: HasComp<ParasiteAIComponent>(held))));
    }

    private bool StoresParasites(Entity<XenoParasiteThrowerComponent> xeno, EntityCoordinates target)
    {
        if (!_interaction.InRangeUnobstructed(xeno, target))
            return false;

        foreach (var uid in _lookup.GetEntitiesInRange(target, 0.5f, LookupFlags.Approximate | LookupFlags.Uncontained))
        {
            if (TryComp(uid, out EggMorpherComponent? morpher) && _hive.FromSameHive(xeno.Owner, uid))
            {
                if (morpher.CurParasites > 0 && xeno.Comp.CurParasites < xeno.Comp.MaxParasites && !HasComp<OnFireComponent>(xeno))
                    return true;

                continue;
            }

            if (HasComp<XenoParasiteComponent>(uid) && HasComp<ParasiteAIComponent>(uid) && !_mobState.IsDead(uid))
                return true;
        }

        return false;
    }

    private void UpdateCausticEmbrace(Entity<XenoDespoilerCausticEmbraceComponent> xeno, XenoLeapComponent leap, MapCoordinates mouse)
    {
        if (!TryGetAim(xeno, mouse, out var start, out var direction, out var distance))
            return;

        var ignored = _size.TryGetSize(xeno, out var size) && size > RMCSizes.SmallXeno
            ? leap.IgnoredCollisionGroupLarge
            : leap.IgnoredCollisionGroupSmall;

        var range = leap.Range;
        var path = GetLeap(xeno, start, direction, Math.Min(distance, range.Float()), (int) ignored);
        path = StopAtMob(
            xeno,
            start,
            path,
            direction,
            uid => _leap.CanHit(uid) && !_mobState.IsIncapacitated(uid),
            out var hit,
            (int) (CollisionGroup.MobCollision | CollisionGroup.MobMask));

        Throws.Add(path);

        if (_catalyze.IsEmpowered(xeno.Owner))
        {
            if (hit != null && !_hive.FromSameHiveOrAlly(xeno.Owner, hit.Value))
                _targets.Add(hit.Value);

            return;
        }

        Circles.Add((path.End, XenoDespoilerCausticEmbraceSystem.SplashRange));
        _mobs.Clear();
        _lookup.GetEntitiesInRange(new MapCoordinates(path.End, start.MapId), XenoDespoilerCausticEmbraceSystem.SplashRange, _mobs);
        foreach (var mob in _mobs)
        {
            if (!HasComp<EntityActiveInvisibleComponent>(mob) && _embrace.IsValidVictim(mob, xeno))
                _targets.Add(mob);
        }
    }

    private EntityCoordinates GetCoordinates(MapCoordinates mouse)
    {
        return _map.TryFindGridAt(mouse, out var grid, out _)
            ? _transform.ToCoordinates(grid, mouse)
            : _transform.ToCoordinates(mouse);
    }
}
