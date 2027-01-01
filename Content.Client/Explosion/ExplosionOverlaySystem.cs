using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameStates;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Explosion;

/// <summary>
///     This system is responsible for showing the client-side explosion effects (light source & fire-overlay). The
///     fire overlay code is just a bastardized version of the atmos plasma fire overlay and uses the same texture.
/// </summary>
public sealed partial class ExplosionOverlaySystem : EntitySystem
{
    [Dependency] private IPrototypeManager _protoMan = default!;
    [Dependency] private IResourceCache _resCache = default!;
    [Dependency] private IOverlayManager _overlayMan = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ExplosionVisualsComponent, ComponentInit>(OnExplosionInit);
        // RMC14
        SubscribeLocalEvent<ExplosionVisualsComponent, ComponentRemove>(OnExplosionRemove);
        SubscribeLocalEvent<ExplosionVisualsTexturesComponent, ComponentRemove>(OnTexturesRemove);
        // RMC14
        SubscribeLocalEvent<ExplosionVisualsComponent, ComponentHandleState>(OnExplosionHandleState);
        _overlayMan.AddOverlay(new ExplosionOverlay(_appearance));
    }

    private void OnExplosionHandleState(EntityUid uid, ExplosionVisualsComponent component, ref ComponentHandleState args)
    {
        if (args.Current is not ExplosionVisualsState state)
            return;

        component.Epicenter = state.Epicenter;
        component.SpaceTiles = state.SpaceTiles;
        component.Tiles.Clear();

        foreach (var (nent, data) in state.Tiles)
        {
            component.Tiles[GetEntity(nent)] = data;
        }

        component.Intensity = state.Intensity;
        component.ExplosionType = state.ExplosionType;
        component.SpaceMatrix = state.SpaceMatrix;
        component.SpaceTileSize = state.SpaceTileSize;
        component.RMCStartTime = state.RMCStartTime; // RMC14
        component.RMCParticlesOverride = state.RMCParticlesOverride; // RMC14
        component.RMCDirection = state.RMCDirection; // RMC14
    }

    // TODO RMC14 upstream might've done this differently.
    private void OnExplosionRemove(Entity<ExplosionVisualsComponent> ent, ref ComponentRemove args)
    {
        if (!TerminatingOrDeleted(ent))
            RemComp<ExplosionVisualsTexturesComponent>(ent);
    }

    private void OnTexturesRemove(Entity<ExplosionVisualsTexturesComponent> ent, ref ComponentRemove args)
    {
        if (!Deleted(ent.Comp.LightEntity))
            QueueDel(ent.Comp.LightEntity);
    }
    // RMC14

    private void OnExplosionInit(EntityUid uid, ExplosionVisualsComponent component, ComponentInit args)
    {
        EnsureComp<ExplosionVisualsTexturesComponent>(uid);

        if (!_protoMan.TryIndex(component.ExplosionType, out ExplosionPrototype? type) ||
            !TryComp(uid, out ExplosionVisualsTexturesComponent? textures))
        {
            return;
        }

        // Map may have been deleted.
        if (_mapSystem.MapExists(component.Epicenter.MapId))
        {
            // spawn in a client-side light source at the epicenter
            var lightEntity = Spawn("ExplosionLight", component.Epicenter);
            var light = _lights.EnsureLight(lightEntity);

            _lights.SetRadius(lightEntity, component.Intensity.Count, light);
            _lights.SetEnergy(lightEntity, component.Intensity.Count, light);
            _lights.SetColor(lightEntity, type.LightColor, light);
            textures.LightEntity = lightEntity;
        }


        textures.FireColor = type.FireColor;
        textures.IntensityPerState = type.IntensityPerState;
        // RMC14
        textures.RMCType = type;
        textures.RMCSeed = uid.Id;
        if (type.PowerPerIntensity > 0)
        {
            AddAllFrames(textures.RMCSmokeFrames, type.TexturePath, type.SmokeStates);
            if (type.SparkTexturePath is { } sparkPath)
                AddAllFrames(textures.RMCSparkFrames, sparkPath, type.SparkStates);
        }
        // RMC14

        var fireRsi = _resCache.GetResource<RSIResource>(type.TexturePath).RSI;
        foreach (var state in fireRsi)
        {
            textures.FireFrames.Add(state.GetFrames(RsiDirection.South));
            if (textures.FireFrames.Count == type.FireStates)
                break;
        }
    }

    // RMC14
    private void AddAllFrames(List<Texture> frames, ResPath path, List<string> states)
    {
        var rsi = _resCache.GetResource<RSIResource>(path).RSI;
        foreach (var state in rsi)
        {
            if (states.Count > 0 && !states.Contains(state.StateId.Name ?? string.Empty))
                continue;

            frames.AddRange(state.GetFrames(RsiDirection.South));
        }
    }
    // RMC14

    public override void Shutdown()
    {
        base.Shutdown();
        _overlayMan.RemoveOverlay<ExplosionOverlay>();
    }
}
