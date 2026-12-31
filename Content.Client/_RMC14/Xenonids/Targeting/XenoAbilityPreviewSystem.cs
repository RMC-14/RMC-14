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
using Content.Shared._RMC14.Xenonids.Construction.Tunnel;
using Content.Shared._RMC14.Xenonids.DeployTraps;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.ResinSurge;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared._RMC14.Xenonids.TailJab;
using Content.Shared._RMC14.Xenonids.Tail_Lash;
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
        _overlay.AddOverlay(new XenoAbilityPreviewOverlay(EntityManager, this));
    }

    public override void Shutdown()
    {
        base.Shutdown();

        if (_overlay.TryGetOverlay<XenoAbilityPreviewOverlay>(out var overlay))
            overlay.ClearEffectSprites();

        _overlay.RemoveOverlay<XenoAbilityPreviewOverlay>();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        TailEffect = null;
        Ready = true;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (!_config.GetCVar(RMCCVars.RMCXenoAbilityPreviews) ||
            _player.LocalEntity is not { } player)
        {
            return;
        }

        if (_ui.GetUIController<ActionUIController>().SelectingTargetFor is not { } action)
            return;

        if (TryComp(action, out EntityTargetActionComponent? entityTarget) &&
            entityTarget.Event is XenoTailJabActionEvent tailJab)
        {
            Ready = HasTailJabTarget(player, (action, entityTarget)) && IsReady(player, action, tailJab);
            return;
        }

        if (!TryComp(action, out WorldTargetActionComponent? worldTarget) ||
            worldTarget.Event is not { } ev)
        {
            return;
        }

        Ready = IsReady(player, action, ev);

        if (ev is not XenoTailStabEvent tailStab ||
            !TryComp(player, out XenoTailStabComponent? stab))
        {
            return;
        }

        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId == MapId.Nullspace)
            return;

        UpdateTailStab((player, stab), (action, worldTarget), tailStab, mouse);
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

    private bool HasTailJabTarget(EntityUid player, Entity<EntityTargetActionComponent> action)
    {
        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId == MapId.Nullspace || GetVisibleTarget(player, action, mouse) is not { } target)
            return false;

        return !TryComp(action, out ActionInRangeUnobstructedComponent? unobstructed) ||
               _interaction.InRangeUnobstructed(player, target, unobstructed.Range);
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

        var cost = GetPlasmaCost(player, ev);
        if (TryComp(actionId, out XenoActionPlasmaComponent? actionPlasma))
            cost = FixedPoint2.Max(cost, actionPlasma.Cost);

        return cost <= FixedPoint2.Zero || _plasma.HasPlasmaPopup(player, cost, doPopup: false);
    }

    private FixedPoint2 GetPlasmaCost(EntityUid player, BaseActionEvent ev)
    {
        return ev switch
        {
            XenoAbductActionEvent => CompOrNull<XenoAbductComponent>(player)?.Cost,
            XenoAcidMineActionEvent => CompOrNull<XenoAcidMineComponent>(player)?.PlasmaCost,
            XenoBombardActionEvent => CompOrNull<XenoBombardComponent>(player)?.PlasmaCost,
            XenoChargeActionEvent => CompOrNull<XenoChargeComponent>(player)?.PlasmaCost,
            XenoDeployTrapsActionEvent => CompOrNull<XenoDeployTrapsComponent>(player)?.PlasmaCost,
            XenoDigTunnelActionEvent tunnel => tunnel.PlasmaCost,
            XenoLeapActionEvent => CompOrNull<XenoLeapComponent>(player)?.PlasmaCost,
            XenoResinSurgeActionEvent surge => surge.PlasmaCost,
            XenoSprayAcidActionEvent => CompOrNull<XenoSprayAcidComponent>(player)?.PlasmaCost,
            XenoTailLashActionEvent => CompOrNull<XenoTailLashComponent>(player)?.Cost,
            _ => null,
        } ?? FixedPoint2.Zero;
    }
}
