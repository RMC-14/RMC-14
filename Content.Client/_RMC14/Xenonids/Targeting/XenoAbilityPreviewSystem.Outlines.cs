using Content.Client._RMC14.Graphics;
using Content.Client.Graphics;
using Content.Client.Viewport;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed partial class XenoAbilityPreviewSystem
{
    private static readonly ProtoId<ShaderPrototype> OutlineShader = "RMCAuraOutline";
    private static readonly Color HostileColor = Color.FromHex("#D7001D");
    private static readonly Color HealColor = Color.FromHex("#7DFF4A");

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly HashSet<EntityUid> _targets = new();
    private readonly HashSet<EntityUid> _outlined = new();
    private Color _targetColor = HostileColor;
    private ShaderInstance? _outline;

    private void UpdateOutlines()
    {
        foreach (var uid in _outlined)
        {
            if (!_targets.Contains(uid))
                _sprite.RemovePostShader(uid, RMCPostShaderIds.PreviewOutline);
        }

        _outlined.Clear();
        if (_targets.Count == 0)
            return;

        _outline ??= _prototypes.Index(OutlineShader).InstanceUnique();
        _outline.SetParameter("outline_color", Ready ? _targetColor : UnreadyColor);
        _outline.SetParameter("outline_width", (float) _eye.MainViewport.GetRenderScale());
        _outline.SetParameter("outline_fullbright", true);

        foreach (var uid in _targets)
        {
            _outlined.Add(uid);
            if (_sprite.HasPostShader(uid, RMCPostShaderIds.PreviewOutline))
                continue;

            _sprite.SetPostShader(uid, new SpriteComponent.PostShaderArgs(RMCPostShaderIds.PreviewOutline, _outline)
            {
                After = ContentPostShaderIds.AfterBaseEffects,
                Before = ContentPostShaderIds.BeforeOutlines,
            });
        }
    }

    private void ShutdownOutlines()
    {
        _targets.Clear();
        UpdateOutlines();
        _outline?.Dispose();
        _outline = null;
    }
}
