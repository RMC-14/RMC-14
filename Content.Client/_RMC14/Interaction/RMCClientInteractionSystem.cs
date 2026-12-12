using Content.Client._RMC14.Movement;
using Content.Client.Actions;
using Content.Client.ContextMenu.UI;
using Content.Client.Gameplay;
using Content.Client.Weapons.Melee;
using Content.Shared._RMC14.Interaction;
using Content.Shared.GameTicking;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Interaction;

public sealed partial class RMCClientInteractionSystem : EntitySystem
{
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IInputManager _inputManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private RMCLagCompensationSystem _rmcLag = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private EntityQuery<PullerComponent> _pullerQuery;
    private EntityQuery<PullableComponent> _pullableQuery;

    private readonly Queue<RMCTryGrabEvent> _requestedGrabs = new();

    public override void Initialize()
    {
        _pullerQuery = GetEntityQuery<PullerComponent>();
        _pullableQuery = GetEntityQuery<PullableComponent>();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);

        CommandBinds.Builder
            .Bind(ContentKeyFunctions.TryPullObject,
                new PointerInputCmdHandler(HandleTryPullObject))
            .Register<RMCClientInteractionSystem>();

        UpdatesOutsidePrediction = true;
        UpdatesBefore.AddRange([typeof(SharedPhysicsSystem), typeof(MeleeWeaponSystem)]);
        UpdatesAfter.Add(typeof(ActionsSystem));
    }

    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        _requestedGrabs.Clear();
    }

    private bool HandleTryPullObject(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (_playerManager.LocalEntity is not { } user)
            return false;

        if (!_pullerQuery.TryComp(user, out var puller))
            return false;

        var entityMenuController = _ui.GetUIController<EntityMenuUIController>();

        // Only look for better targets if
        // a) we didn't get the target from the context menu, and
        // b) we have a valid screen to get new targets from
        if (!entityMenuController.HandlingContextMenuInput
            && _eyeManager.PixelToMap(_inputManager.MouseScreenPosition) is { } mousePos
            && mousePos.MapId != MapId.Nullspace
            && _stateManager.CurrentState is GameplayStateBase screen)
        {
            var clickables = screen.GetClickableEntities(mousePos);

            foreach (var clickable in clickables)
            {
                if (!_pullableQuery.HasComp(clickable)
                    || !_pulling.CanPull(user, clickable, puller))
                {
                    continue;
                }

                uid = clickable;
                break;
            }
        }

        _rmcLag.SendLastRealTick();

        if (_timing.IsFirstTimePredicted)
        {
            _requestedGrabs.Enqueue(new RMCTryGrabEvent(GetNetCoordinates(coords), GetNetEntity(uid)));
        }

        return true;
    }

    public bool IsInteractionTransparency(EntityUid target, EntityUid? localEntity, IEye? eye)
    {
        if (localEntity is not { } user ||
            eye == null ||
            !HasComp<InteractionTransparencyComponent>(target))
        {
            return false;
        }

        if (!TryComp(target, out TransformComponent? entXform) ||
            !TryComp(target, out SpriteComponent? sprite) ||
            !TryComp(user, out TransformComponent? playerXform))
        {
            return false;
        }

        var (spritePos, spriteRot) = _transform.GetWorldPositionRotation(entXform);
        var spriteBox = _sprite.CalculateBounds((target, sprite), spritePos, spriteRot, eye.Rotation);
        var playerPos = _transform.GetMapCoordinates(playerXform).Position;

        return spriteBox.Contains(playerPos);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted)
            return;

        while (_requestedGrabs.TryDequeue(out var grabEvent))
        {
            RaisePredictiveEvent(grabEvent);
        }
    }
}
