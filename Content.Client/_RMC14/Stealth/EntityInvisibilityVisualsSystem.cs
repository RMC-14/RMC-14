using Content.Client._RMC14.Graphics;
using Content.Shared._RMC14.NightVision;
using Content.Shared._RMC14.Stealth;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Invisibility;
using Content.Shared.Ghost;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._RMC14.Stealth;

public sealed partial class EntityInvisibilityVisualsSystem : EntitySystem
{
    private static readonly ProtoId<ShaderPrototype> InvisibleShader = "RMCInvisible";

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private IPlayerManager _player = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Replay ticks need to refresh sprite opacity
        UpdatesOutsidePrediction = true;

        SubscribeLocalEvent<EntityTurnInvisibleComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<EntityTurnInvisibleComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<EntityTurnInvisibleComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        var shader = _prototypes.Index(InvisibleShader).InstanceUnique();
        _sprite.SetPostShader((ent, sprite), new SpriteComponent.PostShaderArgs(RMCPostShaderIds.Invisible, shader)
        {
            After = RMCPostShaderIds.BeforeOpacity,
        });
        SetShaderParams(sprite, CompOrNull<EntityActiveInvisibleComponent>(ent));
    }

    private void OnShutdown(Entity<EntityTurnInvisibleComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        _sprite.RemovePostShader((ent, sprite), RMCPostShaderIds.Invisible);
    }

    private void SetShaderParams(SpriteComponent sprite, EntityActiveInvisibleComponent? activeInvis)
    {
        if (!_sprite.TryGetPostShader(sprite, RMCPostShaderIds.Invisible, out var entry))
            return;

        var opacity = activeInvis?.Opacity ?? 1;
        var greyFactor = activeInvis?.GreyFactor ?? 0;
        var darkFactor = activeInvis?.DarkFactor ?? 0;

        entry.Shader.SetParameter("opacity", opacity);
        entry.Shader.SetParameter("grey_factor", greyFactor);
        entry.Shader.SetParameter("dark_factor", darkFactor);
    }

    public override void Update(float frameTime)
    {
        var marineInvis = EntityQueryEnumerator<EntityTurnInvisibleComponent, SpriteComponent>();
        while (marineInvis.MoveNext(out var uid, out _, out var sprite))
        {
            SetShaderParams(sprite, CompOrNull<EntityActiveInvisibleComponent>(uid));
        }

        var localEntity = _player.LocalEntity;

        // TODO RMC14 having two TurnInvisible components for marine/xeno that share functionality
        // is a bit weird. Consider refactoring to remove some duplication
        var xenoInvis = EntityQueryEnumerator<XenoTurnInvisibleComponent, SpriteComponent, RMCNightVisionVisibleComponent>();
        while (xenoInvis.MoveNext(out var uid, out var invis, out var sprite, out var nightvis))
        {
            // TODO RMC14 Xenos can't use the invis PostShader marines use, because the night vision overlay
            // does not work with post shaders. A future engine update (v286 I believe) should enable a fix.
            // At that point, GreyFactor can also be implemented for xenos.
            var activeInvis = CompOrNull<EntityActiveInvisibleComponent>(uid);
            var opacity = activeInvis?.Opacity ?? 1;
            var darkFactor = activeInvis?.DarkFactor ?? 0;

            if (activeInvis != null && (localEntity != null &&
                (_hive.FromSameHive(uid, localEntity.Value) || HasComp<GhostComponent>(localEntity.Value))))
                nightvis.Transparency = invis.NightVisionTransparencyInvisible;
            else
                nightvis.Transparency = invis.NightVisionTransparencyBase;

            var k = 1 - float.Clamp(darkFactor, 0, 1);
            sprite.Color = (new Color(k, k, k) * invis.BaseColor).WithAlpha(opacity);
        }
    }
}
