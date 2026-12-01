using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Xenonids.Despoiler.Catalyze;
using Content.Shared._RMC14.Xenonids.Projectile;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Barrage;

public sealed class XenoDespoilerAcidBarrageSystem : EntitySystem
{
    [Dependency] private readonly ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly XenoDespoilerCatalyzeSystem _despoilerCatalyze = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private readonly SharedRMCEmoteSystem _rmcEmote = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly XenoProjectileSystem _xenoProjectile = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;

    private EntityQuery<XenoDespoilerComponent> _despoilerQuery;
    private EntityQuery<XenoDespoilerArmedBarrageComponent> _armedQuery;
    private EntityQuery<XenoDespoilerChargingBarrageComponent> _chargingQuery;
    private EntityQuery<XenoDespoilerAcidBarrageProjectileComponent> _projectileQuery;

    private bool _logPrediction = false;

    public override void Initialize()
    {
        _despoilerQuery = GetEntityQuery<XenoDespoilerComponent>();
        _armedQuery = GetEntityQuery<XenoDespoilerArmedBarrageComponent>();
        _chargingQuery = GetEntityQuery<XenoDespoilerChargingBarrageComponent>();
        _projectileQuery = GetEntityQuery<XenoDespoilerAcidBarrageProjectileComponent>();

        SubscribeLocalEvent<XenoDespoilerComponent, XenoDespoilerAcidBarrageActionEvent>(OnAction);

        SubscribeAllEvent<XenoDespoilerBarrageStartChargeRequest>(OnStartChargeRequest);
        SubscribeAllEvent<XenoDespoilerBarrageFireRequest>(OnFireRequest);
    }

    private void OnAction(Entity<XenoDespoilerComponent> ent, ref XenoDespoilerAcidBarrageActionEvent args)
    {
        if (args.Handled || !HasComp<XenoDespoilerAcidBarrageActionComponent>(args.Action))
            return;

        if (_armedQuery.HasComp(ent))
        {
            ResetBarrage(ent, args.Action);
            args.Handled = true;
            return;
        }

        EnsureComp<XenoDespoilerArmedBarrageComponent>(ent);
        _actions.SetToggled(args.Action.Owner, true);
        _popup.PopupClient(Loc.GetString("rmc-despoiler-barrage-armed"), ent, ent);
        args.Handled = true;
    }

    private void OnStartChargeRequest(XenoDespoilerBarrageStartChargeRequest msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } uid)
            return;

        if (!_despoilerQuery.TryComp(uid, out var despoilerComp) ||
            !_armedQuery.HasComp(uid) ||
            _chargingQuery.HasComp(uid))
        {
            return;
        }

        if (!_actionBlocker.CanConsciouslyPerformAction(uid))
            return;

        if (!TryGetBarrageAction(uid, out _, out var action))
            return;

        var charging = EnsureComp<XenoDespoilerChargingBarrageComponent>(uid);
        charging.StartedAt = _timing.CurTime;
        charging.ExpiresAt = _timing.CurTime + action.MaxChargeTime;
        charging.Empowered = _despoilerCatalyze.IsEmpowered((uid, despoilerComp));
        charging.Target = msg.Target;
        charging.SpeedMultiplier = action.ChargingSpeedMultiplier;
        Dirty(uid, charging);

        if (action.ChargeSound is { } sound)
            _audio.PlayPredicted(sound, uid, uid);
    }

    private void OnFireRequest(XenoDespoilerBarrageFireRequest msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } uid)
            return;

        if (!TryComp(uid, out XenoDespoilerComponent? comp))
            return;

        if (!_chargingQuery.TryComp(uid, out var charge))
            return;

        if (!_actionBlocker.CanConsciouslyPerformAction(uid))
        {
            ResetBarrage(uid);
            return;
        }

        var coords = GetCoordinates(msg.Target);
        if (!coords.IsValid(EntityManager))
            coords = GetCoordinates(charge.Target);

        if (TryGetBarrageAction(uid, out var actionEnt, out var action) &&
            _rmcActions.TryUseAction(uid, actionEnt.Owner, uid))
        {
            FireVolley((uid, charge), action, coords);
            _actions.SetCooldown((actionEnt.Owner, null), action.PostFireCooldown);
            _despoilerCatalyze.TakeEmpowerment((uid, comp));
        }

        ResetBarrage(uid);
    }

    private void ResetBarrage(EntityUid uid, EntityUid? actionEnt = null)
    {
        RemCompDeferred<XenoDespoilerChargingBarrageComponent>(uid);
        RemCompDeferred<XenoDespoilerArmedBarrageComponent>(uid);

        if (actionEnt is null && TryGetBarrageAction(uid, out var found, out _))
            actionEnt = found.Owner;

        if (actionEnt is { } id)
            _actions.SetToggled(id, false);
    }

    private bool TryGetBarrageAction(EntityUid xeno,
        out Entity<ActionComponent> actionEnt,
        [NotNullWhen(true)] out XenoDespoilerAcidBarrageActionComponent? action)
    {
        foreach (var entry in _rmcActions.GetActionsWithEvent<XenoDespoilerAcidBarrageActionEvent>(xeno))
        {
            if (!TryComp(entry.Owner, out XenoDespoilerAcidBarrageActionComponent? barrage))
                continue;

            actionEnt = entry;
            action = barrage;
            return true;
        }

        actionEnt = default;
        action = null;
        return false;
    }

    private void FireVolley(Entity<XenoDespoilerChargingBarrageComponent> ent,
        XenoDespoilerAcidBarrageActionComponent action,
        EntityCoordinates target)
    {
        var heldFor = _timing.CurTime - ent.Comp.StartedAt;
        var chargeFrac = Math.Clamp(heldFor / action.MaxChargeTime, 0f, 1f);

        var count = (int) Math.Max(action.MinProjectiles, Math.Round(chargeFrac * action.MaxProjectiles));
        if (ent.Comp.Empowered)
            count += action.EmpowerBonusProjectiles;

        var projectiles = new List<EntityUid>();
        _xenoProjectile.TryShoot(
            ent,
            target,
            FixedPoint2.Zero,
            action.ProjectileId,
            action.FireSound,
            count,
            action.ScatterDegrees,
            action.ProjectileSpeed,
            projectiles: projectiles,
            randomMaxRange: (action.RandomMinRange, action.RandomMaxRange)
        );

        var scaleSpan = _random.NextFloat(action.MinProjectileScale, action.MaxProjectileScale);
        foreach (var projectile in projectiles)
        {
            if (!_projectileQuery.TryComp(projectile, out var projComp))
                continue;

            var scaleFactor = action.MinProjectileScale + (float)_random.NextDouble() * scaleSpan;
            projComp.Scale = new Vector2(scaleFactor, scaleFactor);
            Dirty(projectile, projComp);

            if (_logPrediction)
            {
                var projData = CompOrNull<XenoProjectileShotComponent>(projectile);
                var rangeData = CompOrNull<ProjectileMaxRangeComponent>(projectile);
                Log.Debug($"""
                    Acid Barrage Shot.
                      Shooter:  {ent}
                      ShotId:   {projData?.Id}
                      InSim?    {_timing.InSimulation}
                      CurTick:  {_timing.CurTick}
                      ShotTick: {projData?.ShotAtTick}
                      Angle:    {_xform.GetWorldRotation(projectile).Degrees}
                      Range:    {rangeData?.Max}
                      Scale:    {projComp?.Scale.X}
                    """);
            }
        }

        _rmcEmote.TryEmoteWithChat(ent, ent.Comp.Emote);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<XenoDespoilerChargingBarrageComponent>();
        while (query.MoveNext(out var uid, out var charge))
        {
            if (!_actionBlocker.CanConsciouslyPerformAction(uid))
            {
                ResetBarrage(uid);
                continue;
            }

            if (!TryGetBarrageAction(uid, out _, out var action))
                continue;

            if (now >= charge.ExpiresAt + action.ChargeGracePeriod)
                ResetBarrage(uid);
        }
    }
}
