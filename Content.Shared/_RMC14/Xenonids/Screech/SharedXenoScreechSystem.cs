using Content.Shared._RMC14.Deafness;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.CameraShake;
using Content.Shared._RMC14.Movement;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.Coordinates;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using System.Linq;

namespace Content.Shared._RMC14.Xenonids.Screech;

public sealed class XenoScreechSystem : EntitySystem
{
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly XenoPlasmaSystem _xenoPlasma = default!;
    [Dependency] private readonly EntityLookupSystem _entityLookup = default!;
    [Dependency] private readonly ExamineSystemShared _examineSystem = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly SharedDeafnessSystem _deaf = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly XenoSystem _xeno = default!;
    [Dependency] private readonly RMCCameraShakeSystem _cameraShake = default!;
    [Dependency] private readonly SharedRMCLagCompensationSystem _rmcLagCompensation = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenoScreechComponent, XenoScreechActionEvent>(OnXenoScreechAction);
    }

    private void OnXenoScreechAction(Entity<XenoScreechComponent> xeno, ref XenoScreechActionEvent args)
    {
        if (args.Handled)
            return;

        var attempt = new XenoScreechAttemptEvent();
        RaiseLocalEvent(xeno, ref attempt);

        if (attempt.Cancelled)
            return;

        if (!_xenoPlasma.TryRemovePlasmaPopup(xeno.Owner, xeno.Comp.PlasmaCost))
            return;

        if (!TryComp(xeno, out TransformComponent? xform))
            return;

        args.Handled = true;

        if (_net.IsClient)
            return;

        _audio.PlayPvs(xeno.Comp.Sound, xeno);

        var session = CompOrNull<ActorComponent>(xeno)?.PlayerSession;

        // Catches both marines and parasites
        var lookupRange = MathF.Max(xeno.Comp.ParasiteStunRange, MathF.Max(xeno.Comp.StunRange, xeno.Comp.ParalyzeRange));

        _mobs.Clear();
        // Range widened by lagcomp margin to include entities that have moved
        _entityLookup.GetEntitiesInRange(xform.Coordinates, lookupRange + xeno.Comp.LagCompensationLookupMargin, _mobs,
            LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Approximate);

        // Single loop to handle all targets
        foreach (var receiver in _mobs)
        {
            // Parasites are always stunned
            if (HasComp<XenoParasiteComponent>(receiver))
            {
                if (Stun(xeno, receiver, xeno.Comp.ParasiteStunTime, true, xeno.Comp.ParasiteStunRange, session, false))
                    _cameraShake.ShakeCamera(receiver, xeno.Comp.CloseScreenShakeShakes, xeno.Comp.CloseScreenShakeStrength);

                continue;
            }

            if (!_xeno.CanAbilityAttackTarget(xeno, receiver))
                continue;

            // Check for paralyze first, then for stun
            if (Stun(xeno, receiver, xeno.Comp.ParalyzeTime, false, xeno.Comp.ParalyzeRange, session))
            {
                _cameraShake.ShakeCamera(receiver, xeno.Comp.CloseScreenShakeShakes, xeno.Comp.CloseScreenShakeStrength);
                Deafen(xeno, receiver, xeno.Comp.CloseDeafTime, session);
            }
            else if (Stun(xeno, receiver, xeno.Comp.StunTime, true, xeno.Comp.StunRange, session))
            {
                _cameraShake.ShakeCamera(receiver, xeno.Comp.FarScreenShakeShakes, xeno.Comp.FarScreenShakeStrength);
                Deafen(xeno, receiver, xeno.Comp.FarDeafTime, session);
            }
        }

        if (_net.IsServer)
            SpawnAttachedTo(xeno.Comp.Effect, xeno.Owner.ToCoordinates());
    }

    private bool Stun(EntityUid xeno, EntityUid receiver, TimeSpan time, bool stun, float range, ICommonSession? session, bool occlusionCheck = true)
    {
        if (_mobState.IsDead(receiver))
            return false;

        // Non-expanded range check against the target's lag-compensated position
        var receiverCoords = _rmcLagCompensation.GetCoordinates(receiver, session);
        if (!_transform.InRange(xeno.ToCoordinates(), receiverCoords, range))
            return false;

        // Check line of sight against the target's lag-compensated position
        if (occlusionCheck && !_examineSystem.InRangeUnOccluded(xeno, receiverCoords, range))
            return false;

        if (stun)
            return _stun.TryStun(receiver, time, false);

        return _stun.TryParalyze(receiver, time, false);
    }

    private void Deafen(EntityUid xeno, EntityUid receiver, TimeSpan time, ICommonSession? session)
    {
        if (_mobState.IsDead(receiver))
            return;

        if (!_examineSystem.InRangeUnOccluded(xeno, _rmcLagCompensation.GetCoordinates(receiver, session)))
            return;

        _deaf.TryDeafen(receiver, time, false);
    }
}
