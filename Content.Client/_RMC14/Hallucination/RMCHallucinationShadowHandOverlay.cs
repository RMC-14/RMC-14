using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._RMC14.Hallucination;

public sealed partial class RMCHallucinationShadowHandOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Shader = "RMCHallucinationShadowHand";

    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly RMCHallucinationShadowHandSystem _system;
    private readonly List<ShaderInstance> _shaders = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public RMCHallucinationShadowHandOverlay(RMCHallucinationShadowHandSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (_system.Hands.Count == 0)
            return false;

        if (!_entity.TryGetComponent(_player.LocalEntity, out EyeComponent? eye))
            return false;

        return args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var index = 0;
        foreach (var hand in _system.Hands)
        {
            if ((hand.Count == 0 && hand.Pool <= 0) || hand.Map != args.MapId)
                continue;

            var bounds = new Box2(hand.BoundsMin, hand.BoundsMax);
            if (!bounds.Intersects(args.WorldAABB))
                continue;

            if (_shaders.Count <= index)
                _shaders.Add(_prototypes.Index(Shader).InstanceUnique());

            var shader = _shaders[index++];
            shader.SetParameter("segmentStart", hand.SegmentStarts);
            shader.SetParameter("segmentEnd", hand.SegmentEnds);
            shader.SetParameter("radiusStart", hand.RadiusStarts);
            shader.SetParameter("radiusEnd", hand.RadiusEnds);
            shader.SetParameter("segmentCount", hand.Count);
            shader.SetParameter("alpha", hand.Settings.MaxAlpha);
            shader.SetParameter("seed", hand.Seed);

            var pool = 1 - (1 - hand.Pool) * (1 - hand.Pool);
            shader.SetParameter("poolCenter", hand.Origin);
            shader.SetParameter("poolRadius", hand.Settings.PoolRadius * Math.Clamp(pool, 0, 1));

            var eyeColor = Color.FromSrgb(hand.Settings.EyeColor);
            shader.SetParameter("eyeCenter", hand.Origin - hand.Direction * 0.22f);
            shader.SetParameter("eyeOpen", hand.EyeOpen);
            shader.SetParameter("eyeColor", new Vector3(eyeColor.R, eyeColor.G, eyeColor.B));
            shader.SetParameter("eyeAlpha", hand.Settings.EyeAlpha);
            shader.SetParameter("look", hand.Direction);

            handle.UseShader(shader);
            handle.DrawRect(bounds, Color.White);
        }

        handle.UseShader(null);
    }
}
