using Content.Client._RMC14.Graphics;
using Content.Client.Graphics;
using Content.Client.UserInterface.Systems.Actions;
using Content.Client.Viewport;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Stealth;
using Content.Shared._RMC14.Xenonids.Pierce;
using Content.Shared.Actions.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed partial class XenoAbilityPreviewSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private XenoPierceSystem _pierce = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private static readonly ProtoId<ShaderPrototype> TargetShader = "RMCXenoTargetOutline";

    private readonly HashSet<EntityUid> _targets = new();
    private readonly HashSet<EntityUid> _outlined = new();
    private ShaderInstance _targetShader = default!;

    public override void Initialize()
    {
        base.Initialize();
        _targetShader = _prototypes.Index(TargetShader).InstanceUnique();
        _overlay.AddOverlay(new XenoAbilityPreviewOverlay(EntityManager));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _targets.Clear();
        UpdateOutlines();
        _targetShader.Dispose();

        if (_overlay.TryGetOverlay<XenoAbilityPreviewOverlay>(out var overlay))
            overlay.ClearEffectSprites();

        _overlay.RemoveOverlay<XenoAbilityPreviewOverlay>();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _targets.Clear();
        AddPierceTargets();
        UpdateOutlines();
    }

    private void AddPierceTargets()
    {
        if (!_config.GetCVar(RMCCVars.RMCXenoAbilityPreviews) ||
            _player.LocalEntity is not { } player ||
            !TryComp(player, out XenoPierceComponent? pierce))
        {
            return;
        }

        if (_ui.GetUIController<ActionUIController>().SelectingTargetFor is not { } action ||
            !TryComp(action, out WorldTargetActionComponent? worldTarget) ||
            worldTarget.Event is not XenoPierceActionEvent)
        {
            return;
        }

        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId == MapId.Nullspace)
            return;

        _pierce.GetTargets((player, pierce), mouse, _targets);
        _targets.RemoveWhere(HasComp<EntityActiveInvisibleComponent>);
    }

    private void UpdateOutlines()
    {
        foreach (var uid in _outlined)
        {
            if (!_targets.Contains(uid))
                _sprite.RemovePostShader(uid, RMCPostShaderIds.XenoTarget);
        }

        _outlined.Clear();
        if (_targets.Count == 0)
            return;

        _targetShader.SetParameter("outline_width", (float) _eye.MainViewport.GetRenderScale());
        foreach (var uid in _targets)
        {
            if (!TryComp(uid, out SpriteComponent? sprite))
                continue;

            _outlined.Add(uid);
            if (_sprite.HasPostShader(sprite, RMCPostShaderIds.XenoTarget))
                continue;

            _sprite.SetPostShader(sprite, new SpriteComponent.PostShaderArgs(RMCPostShaderIds.XenoTarget, _targetShader)
            {
                After = ContentPostShaderIds.AfterBaseEffects,
                Before = ContentPostShaderIds.BeforeOutlines,
            });
        }
    }
}
