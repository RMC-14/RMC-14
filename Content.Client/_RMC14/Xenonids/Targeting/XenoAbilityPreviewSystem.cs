using Content.Client._RMC14.Actions;
using Content.Client._RMC14.Xenonids.Stab;
using Content.Client.Actions;
using Content.Client.UserInterface.Systems.Actions;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Stealth;
using Content.Shared._RMC14.Xenonids.Abduct;
using Content.Shared._RMC14.Xenonids.AcidMine;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Burrow;
using Content.Shared._RMC14.Xenonids.Charge;
using Content.Shared._RMC14.Xenonids.Cleave;
using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Construction.Tunnel;
using Content.Shared._RMC14.Xenonids.Crest;
using Content.Shared._RMC14.Xenonids.DeployTraps;
using Content.Shared._RMC14.Xenonids.Despoiler.Embrace;
using Content.Shared._RMC14.Xenonids.Destroy;
using Content.Shared._RMC14.Xenonids.Dislocate;
using Content.Shared._RMC14.Xenonids.Energy;
using Content.Shared._RMC14.Xenonids.Fling;
using Content.Shared._RMC14.Xenonids.Fortify;
using Content.Shared._RMC14.Xenonids.Headbutt;
using Content.Shared._RMC14.Xenonids.Heal;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Lunge;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Projectile.Bone;
using Content.Shared._RMC14.Xenonids.Projectile.Parasite;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Ball;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Dissolver;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Scattered;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Shotgun;
using Content.Shared._RMC14.Xenonids.Punch;
using Content.Shared._RMC14.Xenonids.ResinSurge;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared._RMC14.Xenonids.Retrieve;
using Content.Shared._RMC14.Xenonids.Screech;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared._RMC14.Xenonids.Stomp;
using Content.Shared._RMC14.Xenonids.Sweep;
using Content.Shared._RMC14.Xenonids.TailJab;
using Content.Shared._RMC14.Xenonids.TailSeize;
using Content.Shared._RMC14.Xenonids.Tail_Lash;
using Content.Shared._RMC14.Xenonids.Tumble;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed partial class XenoAbilityPreviewSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private XenoEnergySystem _energy = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private RMCActionsSystem _rmcActions = default!;
    [Dependency] private XenoTailStabSystem _tailStab = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public static readonly Color UnreadyColor = Color.FromHex("#A6A6A6");

    public bool Ready { get; private set; } = true;
    public EntProtoId? TailEffect { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedEyeSystem)); // entity & eye positions are lerped before this
        _overlay.AddOverlay(new XenoAbilityPreviewOverlay(EntityManager, this));
    }

    public override void Shutdown()
    {
        base.Shutdown();

        if (_overlay.TryGetOverlay<XenoAbilityPreviewOverlay>(out var overlay))
            overlay.ClearEffectSprites();

        _overlay.RemoveOverlay<XenoAbilityPreviewOverlay>();
        ShutdownOutlines();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        TailEffect = null;
        Ready = true;
        Flight = null;
        ValidLocation = false;
        Spread.Clear();
        DeadZone.Clear();
        Throws.Clear();
        Circles.Clear();
        Area.Clear();
        _targets.Clear();
        _targetColor = HostileColor;
        UpdatePreview();
        UpdateOutlines();
    }

    private void UpdatePreview()
    {
        if (!_config.GetCVar(RMCCVars.RMCXenoAbilityPreviews) ||
            _player.LocalEntity is not { } player)
        {
            return;
        }

        if (_ui.GetUIController<ActionUIController>().SelectingTargetFor is not { } action)
        {
            if (!UpdateHovered(player))
                UpdateBarrage(player);

            return;
        }

        if (TryComp(action, out EntityTargetActionComponent? entityTarget) &&
            entityTarget.Event is XenoRetrieveActionEvent retrieveEvent)
        {
            if (TryComp(player, out XenoRetrieveComponent? retrieve))
                UpdateRetrieve((player, retrieve), (action, entityTarget), retrieveEvent);

            return;
        }

        if (entityTarget?.Event
            is XenoTailJabActionEvent
            or XenoFlingActionEvent
            or XenoPunchActionEvent
            or XenoCleaveActionEvent
            or XenoHeadbuttActionEvent
            or XenoDislocateActionEvent)
        {
            UpdateEntityTarget(player, (action, entityTarget), entityTarget.Event);
            return;
        }

        if (!TryComp(action, out WorldTargetActionComponent? worldTarget) ||
            worldTarget.Event is not { } ev)
        {
            return;
        }

        Ready = IsReady(player, action, ev);

        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId == MapId.Nullspace)
            return;

        switch (ev)
        {
            case XenoTailStabEvent tailStab when TryComp(player, out XenoTailStabComponent? stab):
                UpdateTailStab((player, stab), (action, worldTarget), tailStab, mouse);
                break;
            case XenoTailSeizeActionEvent when TryComp(player, out XenoTailSeizeComponent? seize):
                UpdateTailSeize((player, seize), action, mouse);
                break;
            case XenoBombardActionEvent when TryComp(player, out XenoBombardComponent? bombard):
                UpdateBombard((player, bombard), mouse);
                break;
            case XenoBoneChipsActionEvent when TryComp(player, out XenoBoneChipsComponent? chips):
                UpdateShot(player, action, chips.ProjectileId, chips.Speed, mouse);
                break;
            case XenoThrowParasiteActionEvent when TryComp(player, out XenoParasiteThrowerComponent? thrower):
                UpdateThrowParasite((player, thrower), mouse);
                break;
            case XenoLeapActionEvent when TryComp(player, out XenoLeapComponent? leap) && TryComp(player, out XenoDespoilerCausticEmbraceComponent? embrace):
                UpdateCausticEmbrace((player, embrace), leap, mouse);
                break;
            case XenoAcidBallActionEvent when TryComp(player, out XenoAcidBallComponent? ball):
                UpdateAcidBall((player, ball), mouse);
                break;
            case XenoAcidShotgunActionEvent when TryComp(player, out XenoAcidShotgunComponent? shotgun):
                UpdateAcidShotgun((player, shotgun), mouse);
                break;
            case XenoScatteredSpitActionEvent when TryComp(player, out XenoScatteredSpitComponent? scattered):
                UpdateScatteredSpit((player, scattered), mouse);
                break;
            case XenoDissolverBombardActionEvent bombardEvent when TryComp(player, out XenoDissolverBombardComponent? dissolver):
                UpdateDissolverBombard((player, dissolver), action, bombardEvent, mouse);
                break;
            case XenoDestroyActionEvent when TryComp(player, out XenoDestroyComponent? destroy):
                UpdateDestroy((player, destroy), mouse);
                break;
            case XenoExpandWeedsActionEvent expand:
                UpdateExpandWeeds(player, expand, mouse);
                break;
            case XenoHealActionEvent when TryComp(player, out XenoHealComponent? heal):
                UpdateHeal((player, heal), mouse);
                break;
            case XenoLungeActionEvent:
                UpdateLunge(player, action, mouse);
                break;
            case XenoTumbleActionEvent when TryComp(player, out XenoTumbleComponent? tumble):
                UpdateTumble((player, tumble), mouse);
                break;
        }
    }

    private void UpdateEntityTarget(EntityUid player, Entity<EntityTargetActionComponent> action, EntityTargetActionEvent ev)
    {
        Ready = IsReady(player, action, ev);
        var hasRange = ev is not XenoTailJabActionEvent;
        if (hasRange)
            Circles.Add((_transform.GetMapCoordinates(player).Position, GetTargetRange(player, action, ev)));

        if (GetReachableTarget(player, action) is not { } target)
        {
            Ready &= hasRange;
            return;
        }

        switch (ev)
        {
            case XenoFlingActionEvent when TryComp(player, out XenoFlingComponent? fling):
                UpdateFling((player, fling), target);
                break;
            case XenoPunchActionEvent when TryComp(player, out XenoPunchComponent? punch):
                UpdatePunch((player, punch), target);
                break;
            case XenoCleaveActionEvent cleaveEvent when TryComp(player, out XenoCleaveComponent? cleave):
                UpdateCleave((player, cleave), target, cleaveEvent.Flings);
                break;
            case XenoHeadbuttActionEvent when TryComp(player, out XenoHeadbuttComponent? headbutt):
                UpdateHeadbutt((player, headbutt), target);
                break;
            case XenoDislocateActionEvent when TryComp(player, out XenoDislocateComponent? dislocate):
                UpdateDislocate((player, dislocate), target);
                break;
        }
    }

    private void UpdateTailStab(
        Entity<XenoTailStabComponent> stab,
        Entity<WorldTargetActionComponent> action,
        XenoTailStabEvent ev,
        MapCoordinates mouse)
    {
        if (!_actions.ValidateWorldTarget(stab, _transform.ToCoordinates(mouse), action))
        {
            Ready = false;
            return;
        }

        var stats = _tailStab.GetStats(stab, ev.UseAltTailStab);
        if (!TryComp(action, out EntityTargetActionComponent? entityTarget) ||
            GetVisibleTarget(stab, (action, entityTarget), mouse) is not { } target ||
            !_tailStab.CanHit(stab, target, stats))
        {
            return;
        }

        TailEffect = _tailStab.GetEffects(stab, target, stats).Tail;
    }

    private EntityUid? GetReachableTarget(EntityUid player, Entity<EntityTargetActionComponent> action)
    {
        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId == MapId.Nullspace || GetVisibleTarget(player, action, mouse) is not { } target)
            return null;

        if (TryComp(action, out ActionInRangeUnobstructedComponent? unobstructed) &&
            !_interaction.InRangeUnobstructed(player, target, unobstructed.Range))
        {
            return null;
        }

        return target;
    }

    private EntityUid? GetVisibleTarget(EntityUid player, Entity<EntityTargetActionComponent> action, MapCoordinates mouse)
    {
        if (_rmcActions.GetActionTarget(player, action.Owner, mouse) is not { } target ||
            HasComp<EntityActiveInvisibleComponent>(target) ||
            !_actions.ValidateEntityTarget(player, target, action))
        {
            return null;
        }

        return target;
    }

    private bool IsReady(EntityUid player, EntityUid actionId, BaseActionEvent ev)
    {
        if (_actions.GetAction(actionId) is not { } action || !_actions.ValidAction(action))
            return false;

        if (ev is XenoBurrowActionEvent &&
            TryComp(player, out XenoBurrowComponent? burrow) &&
            (burrow.Active ? burrow.NextTunnelAt : burrow.NextBurrowAt) > _timing.CurTime)
        {
            return false;
        }

        if (HasComp<XenoRestingComponent>(player) &&
            (BlockedByResting(ev) || HasComp<ActionBlockIfRestingComponent>(actionId)))
        {
            return false;
        }

        if (BlockedByStance(player, ev))
            return false;

        if (TryComp(actionId, out XenoActionEnergyComponent? actionEnergy) &&
            (!TryComp(player, out XenoEnergyComponent? energy) || !_energy.HasEnergy((player, energy), actionEnergy.Cost)))
        {
            return false;
        }

        var cost = GetPlasmaCost(player, ev);
        if (TryComp(actionId, out XenoActionPlasmaComponent? actionPlasma))
            cost = FixedPoint2.Max(cost, actionPlasma.Cost);

        return cost <= FixedPoint2.Zero || _plasma.HasPlasmaPopup(player, cost, doPopup: false);
    }

    private static bool BlockedByResting(BaseActionEvent ev)
    {
        return ev
            is XenoFlingActionEvent
            or XenoPunchActionEvent
            or XenoLungeActionEvent
            or XenoHeadbuttActionEvent
            or XenoLeapActionEvent
            or XenoStompActionEvent
            or XenoTailSweepActionEvent
            or XenoScreechActionEvent;
    }

    private bool BlockedByStance(EntityUid player, BaseActionEvent ev)
    {
        var fortify = CompOrNull<XenoFortifyComponent>(player);
        return ev switch
        {
            XenoHeadbuttActionEvent => fortify is { Fortified: true, CanHeadbuttFortified: false },
            XenoTailSweepActionEvent => fortify is { Fortified: true } || CompOrNull<XenoCrestComponent>(player) is { Lowered: true },
            _ => false,
        };
    }

    private FixedPoint2 GetPlasmaCost(EntityUid player, BaseActionEvent ev)
    {
        return ev switch
        {
            XenoAbductActionEvent => CompOrNull<XenoAbductComponent>(player)?.Cost,
            XenoAcidBallActionEvent => CompOrNull<XenoAcidBallComponent>(player)?.PlasmaCost,
            XenoAcidMineActionEvent => CompOrNull<XenoAcidMineComponent>(player)?.PlasmaCost,
            XenoAcidShotgunActionEvent => CompOrNull<XenoAcidShotgunComponent>(player)?.PlasmaCost,
            XenoBombardActionEvent => CompOrNull<XenoBombardComponent>(player)?.PlasmaCost,
            XenoChargeActionEvent => CompOrNull<XenoChargeComponent>(player)?.PlasmaCost,
            XenoDeployTrapsActionEvent => CompOrNull<XenoDeployTrapsComponent>(player)?.PlasmaCost,
            XenoDigTunnelActionEvent tunnel => tunnel.PlasmaCost,
            XenoDissolverBombardActionEvent bombard => bombard.PlasmaCost,
            XenoLeapActionEvent => CompOrNull<XenoLeapComponent>(player)?.PlasmaCost,
            XenoResinSurgeActionEvent surge => surge.PlasmaCost,
            XenoScatteredSpitActionEvent => CompOrNull<XenoScatteredSpitComponent>(player)?.PlasmaCost,
            XenoScreechActionEvent => CompOrNull<XenoScreechComponent>(player)?.PlasmaCost,
            XenoStompActionEvent => CompOrNull<XenoStompComponent>(player)?.PlasmaCost,
            XenoSprayAcidActionEvent => CompOrNull<XenoSprayAcidComponent>(player)?.PlasmaCost,
            XenoTailLashActionEvent => CompOrNull<XenoTailLashComponent>(player)?.Cost,
            XenoTailSweepActionEvent => CompOrNull<XenoTailSweepComponent>(player)?.PlasmaCost,
            _ => null,
        } ?? FixedPoint2.Zero;
    }
}
