using System.Numerics;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Line;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Effects;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.Coordinates;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Retrieve;

public sealed partial class XenoRetrieveSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private LineSystem _line = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private SharedRMCEmoteSystem _rmcEmote = default!;
    [Dependency] private RMCSizeStunSystem _rmcSize = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;
    [Dependency] private XenoEffectSystem _xenoEffect = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoRetrieveComponent, XenoRetrieveActionEvent>(OnXenoRetrieveAction);
        SubscribeLocalEvent<XenoRetrieveComponent, XenoRetrieveDoAfterEvent>(OnXenoRetrieveDoAfter);
    }

    private void OnXenoRetrieveAction(Entity<XenoRetrieveComponent> xeno, ref XenoRetrieveActionEvent args)
    {
        var target = args.Target;
        if (!CanRetrieve(xeno, target))
            return;

        args.Handled = true;
        var ev = new XenoRetrieveDoAfterEvent(GetNetEntity(args.Action));
        var doAfter = new DoAfterArgs(EntityManager, xeno, xeno.Comp.Delay, ev, xeno, target)
        {
            BreakOnMove = true,
            DistanceThreshold = xeno.Comp.Range,
            DuplicateCondition = DuplicateConditions.SameEvent
        };

        if (_doAfter.TryStartDoAfter(doAfter))
        {
            var tiles = _line.DrawLine(xeno.Owner.ToCoordinates(), target.ToCoordinates(), TimeSpan.Zero, xeno.Comp.Range, out _);
            _xenoEffect.SpawnWindup(xeno, tiles, xeno.Comp.Visual);

            if (xeno.Comp.Emote is { } emote)
                _rmcEmote.TryEmoteWithChat(xeno, emote);
        }
    }

    public bool CanRetrieve(Entity<XenoRetrieveComponent> xeno, EntityUid target, bool popup = true)
    {
        if (!_hive.FromSameHive(xeno.Owner, target))
        {
            var msg = Loc.GetString("rmc-xeno-not-same-hive");
            if (popup)
                _popup.PopupClient(msg, xeno, xeno, PopupType.SmallCaution);

            return false;
        }

        if (xeno.Owner == target)
        {
            var msg = Loc.GetString("rmc-xeno-retrieve-self");
            if (popup)
                _popup.PopupClient(msg, xeno, xeno, PopupType.SmallCaution);

            return false;
        }

        if (_mobState.IsDead(target))
        {
            if (popup)
                _popup.PopupClient(Loc.GetString("rmc-xeno-retrieve-dead", ("target", target)), xeno, xeno, PopupType.SmallCaution);

            return false;
        }

        if (Transform(target).Anchored)
        {
            var msg = Loc.GetString("rmc-xeno-retrieve-anchored");
            if (popup)
                _popup.PopupClient(msg, xeno, xeno, PopupType.SmallCaution);

            return false;
        }

        if (_rmcSize.TryGetSize(target, out var size) &&
            size > xeno.Comp.SizeLimit &&
            _mobState.IsAlive(target) &&
            !HasComp<XenoRestingComponent>(target) &&
            !_standing.IsDown(target) &&
            !HasComp<XenoRestingComponent>(target))
        {
            var msg = Loc.GetString("rmc-xeno-retrieve-too-big", ("target", target));
            if (popup)
                _popup.PopupClient(msg, xeno, xeno, PopupType.SmallCaution);

            return false;
        }

        if (!_interaction.InRangeUnobstructed(xeno.Owner, target, xeno.Comp.Range, CollisionGroup.Impassable))
        {
            var msg = Loc.GetString("rmc-xeno-retrieve-blocked", ("target", target));
            if (popup)
                _popup.PopupClient(msg, xeno, xeno, PopupType.SmallCaution);

            return false;
        }

        return true;
    }

    private void OnXenoRetrieveDoAfter(Entity<XenoRetrieveComponent> xeno, ref XenoRetrieveDoAfterEvent args)
    {
        _xenoEffect.StopWindup(xeno);

        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;

        if (!TryGetEntity(args.Action, out var action))
            return;

        if (!_interaction.InRangeUnobstructed(xeno.Owner, target, xeno.Comp.Range, CollisionGroup.Impassable))
        {
            var msg = Loc.GetString("rmc-xeno-retrieve-blocked", ("target", target));
            _popup.PopupClient(msg, xeno, xeno, PopupType.SmallCaution);
            return;
        }

        var userCoords = _transform.GetMapCoordinates(xeno);
        var targetCoords = _transform.GetMapCoordinates(target);
        if (userCoords.MapId != targetCoords.MapId)
            return;

        var direction = userCoords.Position - targetCoords.Position;
        direction += direction.Normalized();
        if (direction == Vector2.Zero)
            return;

        if (!TryComp(target, out PhysicsComponent? physics))
            return;

        if (!_rmcActions.TryUseAction(xeno, action.Value, target))
            return;

        _rmcPulling.TryStopAllPullsFromAndOn(target);

        var length = direction.Length();
        var distance = Math.Clamp(length, 0.1f, xeno.Comp.Range);
        direction *= distance / length;
        var impulse = direction.Normalized() * xeno.Comp.Force * physics.Mass;
        var retrieved = EnsureComp<XenoBeingRetrievedComponent>(target);
        retrieved.EndTime = _timing.CurTime + TimeSpan.FromSeconds(direction.Length() / xeno.Comp.Force);
        Dirty(target, retrieved);

        _physics.ApplyLinearImpulse(target, impulse, body: physics);
        _physics.SetBodyStatus(target, physics, BodyStatus.InAir);

        var selfMessage = Loc.GetString("rmc-xeno-retrieve-finish-self", ("target", target));
        _popup.PopupClient(selfMessage, xeno, xeno);

        var others = Filter.PvsExcept(xeno).Recipients;
        foreach (var other in others)
        {
            if (other.AttachedEntity is not { } otherEnt)
                continue;

            if (otherEnt == target)
            {
                var targetMessage = Loc.GetString("rmc-xeno-retrieve-finish-target", ("user", xeno));
                _popup.PopupEntity(targetMessage, xeno, otherEnt);
            }
            else
            {
                var otherMessage = Loc.GetString("rmc-xeno-retrieve-finish-others", ("user", Identity.Name(xeno, EntityManager, otherEnt)), ("target", Identity.Name(target, EntityManager, otherEnt)));
                _popup.PopupEntity(otherMessage, xeno, otherEnt);
            }
        }
        _audio.PlayPredicted(xeno.Comp.Sound, xeno, xeno);
    }

    private void StopRetrieve(Entity<XenoBeingRetrievedComponent> retrieved)
    {
        if (TryComp(retrieved, out PhysicsComponent? physics))
        {
            _physics.SetLinearVelocity(retrieved, Vector2.Zero, body: physics);
            _physics.SetBodyStatus(retrieved, physics, BodyStatus.OnGround);
        }

        RemCompDeferred<XenoBeingRetrievedComponent>(retrieved);
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        var leaping = EntityQueryEnumerator<XenoBeingRetrievedComponent>();
        while (leaping.MoveNext(out var uid, out var comp))
        {
            if (time < comp.EndTime)
                continue;

            StopRetrieve((uid, comp));
        }
    }
}
