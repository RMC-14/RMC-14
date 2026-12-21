using System.Numerics;
using Content.Shared._RMC14.Hallucination;
using Content.Shared.StatusEffectNew.Components;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Hallucination;

public sealed class RMCHallucinationShadowEyesOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Shader = "RMCHallucinationShadowEyes";
    private static readonly Vector2 Far = new(100000, 100000);

    [Dependency] private readonly IEntityManager _entity = default!;
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private readonly IInputManager _input = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public EntityUid? Effect;
    public float Seed;

    private RMCHallucinationShadowEyesComponent? _settings;
    private float _fade;
    private float _strength;

    public RMCHallucinationShadowEyesOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entity.System<SharedTransformSystem>();
        _shader = _prototypes.Index(Shader).InstanceUnique();
    }

    public void Reset()
    {
        Effect = null;
        _settings = null;
        _fade = 0;
        _strength = 0;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        var active = false;
        if (Effect is { } effect &&
            _entity.TryGetComponent(effect, out RMCHallucinationShadowEyesComponent? settings) &&
            _entity.TryGetComponent(effect, out StatusEffectComponent? status) &&
            status.AppliedTo == _player.LocalEntity)
        {
            active = true;
            _settings = settings;
            _strength = status.EndEffectTime is { } end
                ? Math.Clamp((float) (end - _timing.CurTime).TotalSeconds / settings.FullIntensityRemaining, settings.MinIntensity, 1)
                : 1;
        }

        if (_settings == null)
            return;

        _fade = active
            ? MathF.Min(_fade + args.DeltaSeconds / _settings.FadeIn, 1)
            : MathF.Max(_fade - args.DeltaSeconds / _settings.FadeOut, 0);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (_settings == null || _fade <= 0)
            return false;

        if (!_entity.TryGetComponent(_player.LocalEntity, out EyeComponent? eye))
            return false;

        return args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null || _settings is not { } settings)
            return;

        var player = Far;
        if (_player.LocalEntity is { } local)
        {
            var coords = _transform.GetMapCoordinates(local);
            if (coords.MapId == args.MapId)
                player = coords.Position;
        }

        var cursor = Far;
        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId == args.MapId)
            cursor = mouse.Position;

        var color = Color.FromSrgb(settings.EyeColor);
        var altColor = Color.FromSrgb(settings.AltEyeColor);

        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("intensity", _fade * _strength);
        _shader.SetParameter("seed", Seed);
        _shader.SetParameter("cellSize", settings.CellSize);
        _shader.SetParameter("chance", settings.Chance);
        _shader.SetParameter("period", (float) settings.Period.TotalSeconds);
        _shader.SetParameter("visibleFraction", settings.VisibleFraction);
        _shader.SetParameter("blinkEvery", (float) settings.BlinkEvery.TotalSeconds);
        _shader.SetParameter("darkness", settings.Darkness);
        _shader.SetParameter("maxAlpha", settings.MaxAlpha);
        _shader.SetParameter("eyeColor", new Vector3(color.R, color.G, color.B));
        _shader.SetParameter("altEyeColor", new Vector3(altColor.R, altColor.G, altColor.B));
        _shader.SetParameter("altEyeChance", settings.AltEyeChance);
        _shader.SetParameter("swarmSize", settings.SwarmSize);
        _shader.SetParameter("swarmChance", settings.SwarmChance);
        _shader.SetParameter("swarmDensity", settings.SwarmDensity);
        _shader.SetParameter("swarmPeriod", (float) settings.SwarmPeriod.TotalSeconds);
        _shader.SetParameter("swarmDuration", (float) settings.SwarmDuration.TotalSeconds);
        _shader.SetParameter("playerPos", player);
        _shader.SetParameter("cursorPos", cursor);
        _shader.SetParameter("playerVanishRange", settings.PlayerVanishRange);
        _shader.SetParameter("flinchRange", settings.FlinchRange);
        _shader.SetParameter("cursorVanishRange", settings.CursorVanishRange);

        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
