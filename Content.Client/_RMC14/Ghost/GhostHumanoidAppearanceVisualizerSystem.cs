using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Client.DisplacementMap;
using Content.Client.Humanoid;
using Content.Shared._RMC14.Ghost;
using Content.Shared._RMC14.Webbing;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Client._RMC14.Ghost;

public sealed partial class GhostHumanoidAppearanceVisualizerSystem : EntitySystem
{
    [Dependency] private DisplacementMapSystem _displacement = default!;
    [Dependency] private HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly Dictionary<EntProtoId, CachedClothingData?> _clothingCache = new();
    private readonly Dictionary<EntProtoId, CachedItemData?> _itemCache = new();

    private static readonly Dictionary<string, string> EquippedStateSlotMap = new()
    {
        {"head", "HELMET"},
        {"eyes", "EYES"},
        {"ears", "EARS"},
        {"ears2", "EARS"},
        {"mask", "MASK"},
        {"outerClothing", "OUTERCLOTHING"},
        {"jumpsuit", "INNERCLOTHING"},
        {"neck", "NECK"},
        {"back", "BACKPACK"},
        {"belt", "BELT"},
        {"gloves", "HAND"},
        {"shoes", "FEET"},
        {"id", "IDCARD"},
        {"pocket1", "POCKET1"},
        {"pocket2", "POCKET2"},
        {"suitstorage", "SUITSTORAGE"},
    };

    private static readonly object[] TemplateLayers =
    {
        HumanoidVisualLayers.Chest,
        HumanoidVisualLayers.Head,
        HumanoidVisualLayers.Snout,
        HumanoidVisualLayers.Eyes,
        HumanoidVisualLayers.RArm,
        HumanoidVisualLayers.LArm,
        HumanoidVisualLayers.RLeg,
        HumanoidVisualLayers.LLeg,
        HumanoidVisualLayers.UndergarmentBottom,
        HumanoidVisualLayers.UndergarmentTop,
        "jumpsuit",
        HumanoidVisualLayers.LFoot,
        HumanoidVisualLayers.RFoot,
        HumanoidVisualLayers.LHand,
        HumanoidVisualLayers.RHand,
        HumanoidVisualLayers.Handcuffs,
        "gloves",
        "shoes",
        "id",
        "ears",
        "eyes",
        "belt",
        "outerClothing",
        WebbingVisualLayers.Base,
        "back",
        HumanoidVisualLayers.FacialHair,
        "neck",
        HumanoidVisualLayers.Hair,
        HumanoidVisualLayers.HeadSide,
        HumanoidVisualLayers.HeadTop,
        HumanoidVisualLayers.Tail,
        "mask",
    };

    public override void Initialize()
    {
        SubscribeLocalEvent<GhostHumanoidAppearanceComponent, ComponentStartup>(OnAppearanceStartup);
        SubscribeLocalEvent<GhostHumanoidAppearanceComponent, AfterAutoHandleStateEvent>(OnAppearanceState);
        SubscribeLocalEvent<GhostHumanoidAppearanceComponent, ComponentShutdown>(OnAppearanceShutdown);
    }

    private void OnAppearanceStartup(Entity<GhostHumanoidAppearanceComponent> ent, ref ComponentStartup args)
    {
        RefreshLayers(ent);
    }

    private void OnAppearanceState(Entity<GhostHumanoidAppearanceComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        RefreshLayers(ent);
    }

    private void RefreshLayers(Entity<GhostHumanoidAppearanceComponent> ent)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;

        var visuals = EnsureComp<GhostHumanoidAppearanceVisualsComponent>(ent);
        EnsureTemplateLayers((ent.Owner, sprite));
        ClearLayers((ent.Owner, sprite, visuals));

        visuals.OriginalScale ??= sprite.Scale;
        _sprite.SetScale((ent.Owner, sprite), visuals.OriginalScale.Value);

        if (sprite.AllLayers.Any())
            _sprite.LayerSetVisible((ent.Owner, sprite), 0, false);

        _humanoid.RefreshAppearance(ent.Owner, ent.Comp.Appearance, sprite);

        if (_prototype.TryIndex(ent.Comp.Appearance.Species, out SpeciesPrototype? species) &&
            _prototype.TryIndex(species.Prototype, out EntityPrototype? speciesPrototype) &&
            speciesPrototype.TryComp(out SpriteComponent? speciesSprite, _compFactory) &&
            speciesSprite.Scale != Vector2.One)
        {
            _sprite.SetScale((ent.Owner, sprite), speciesSprite.Scale);
        }

        var speciesId = (string?)ent.Comp.Appearance.Species;
        var insertionIndices = new Dictionary<string, int>();

        foreach (var clothing in ent.Comp.Clothing)
        {
            AddClothingLayers((ent.Owner, sprite, visuals), clothing, speciesId, insertionIndices);
        }

        foreach (var heldItem in ent.Comp.HeldItems)
        {
            AddHeldItemLayers((ent.Owner, sprite, visuals), heldItem, insertionIndices);
        }

        var ev = new GhostAppearanceLayersRefreshedEvent();
        RaiseLocalEvent(ent, ref ev);
    }

    private void AddClothingLayers(
        Entity<SpriteComponent, GhostHumanoidAppearanceVisualsComponent> ent,
        GhostClothingSnapshot snapshot,
        string? speciesId,
        Dictionary<string, int> insertionIndices)
    {
        AddMainClothingLayers(ent, snapshot, speciesId, insertionIndices);

        foreach (var accessory in snapshot.Accessories)
        {
            AddAccessoryLayer((ent.Owner, ent.Comp1, ent.Comp2), accessory, insertionIndices);
        }

        if (snapshot.Webbing != null)
            AddWebbingLayer((ent.Owner, ent.Comp1, ent.Comp2), snapshot.Webbing, insertionIndices);
    }

    private void AddMainClothingLayers(
        Entity<SpriteComponent, GhostHumanoidAppearanceVisualsComponent> ent,
        GhostClothingSnapshot snapshot,
        string? speciesId,
        Dictionary<string, int> insertionIndices)
    {
        if (snapshot.PrototypeId is not { } protoId)
            return;

        var data = GetClothingData(protoId);
        if (data == null)
            return;

        var effectiveEquippedPrefix = snapshot.EquippedPrefix ?? data.EquippedPrefix;
        var effectiveEquippedState = snapshot.EquippedState ?? data.EquippedState;

        var rsi = data.Rsi;
        var rsiPath = data.RsiPath;
        if (snapshot.ClothingRsiPath is { } clothingRsiPath)
        {
            rsiPath = clothingRsiPath.ToString();
            rsi = null;
            if (_resourceCache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / clothingRsiPath, out var overrideRes))
                rsi = overrideRes.RSI;
        }

        if (!TryResolveEquippedVisuals(
                data.ClothingVisuals,
                effectiveEquippedPrefix,
                effectiveEquippedState,
                snapshot.Slot,
                speciesId,
                rsiPath,
                rsi,
                out var layers))
        {
            return;
        }

        var i = 0;
        foreach (var layer in layers)
        {
            var key = layer.MapKeys?.FirstOrDefault() ?? $"{snapshot.Slot}-{i}";
            var renderKey = $"ghosthum-clothing-{snapshot.Slot}-{key}";

            var layerCopy = _serialization.CreateCopy(layer, notNullableOverride: true);
            if (string.IsNullOrWhiteSpace(layerCopy.RsiPath))
                layerCopy.RsiPath = rsiPath;
            layerCopy.Offset += snapshot.SlotOffset;

            if (CanApplyLayer(layerCopy, rsi))
            {
                var index = ResolveLayerIndex((ent.Owner, ent.Comp1), snapshot.Slot, renderKey, insertionIndices);
                _sprite.LayerSetData((ent.Owner, ent.Comp1), index, layerCopy);
                ent.Comp2.RenderedLayers.Add(renderKey);

                if (snapshot.Displacement != null &&
                    _displacement.TryAddDisplacement(snapshot.Displacement, (ent.Owner, ent.Comp1), index, renderKey, out var dispKey))
                {
                    ent.Comp2.RenderedLayers.Add(dispKey);

                    Entity<SpriteComponent?> spriteEnt = (ent.Owner, ent.Comp1);
                    if (_sprite.LayerMapTryGet(spriteEnt, dispKey, out var dispIdx, false))
                        insertionIndices[snapshot.Slot] = dispIdx;
                }
            }

            i++;
        }
    }

    private void AddAccessoryLayer(
        Entity<SpriteComponent, GhostHumanoidAppearanceVisualsComponent> ent,
        GhostAccessorySnapshot accessory,
        Dictionary<string, int> insertionIndices)
    {
        var renderKey = $"ghosthum-accessory-{accessory.LayerKey}";
        var layer = new PrototypeLayerData
        {
            RsiPath = accessory.Sprite.ToString(),
            State = accessory.State,
            Visible = accessory.Visible,
        };

        if (!CanApplyLayer(layer))
            return;

        var index = ResolveLayerIndex((ent.Owner, ent.Comp1), accessory.BookmarkKey, renderKey, insertionIndices);
        _sprite.LayerSetData((ent.Owner, ent.Comp1), index, layer);
        ent.Comp2.RenderedLayers.Add(renderKey);
    }

    private void AddWebbingLayer(
        Entity<SpriteComponent, GhostHumanoidAppearanceVisualsComponent> ent,
        GhostWebbingSnapshot webbing,
        Dictionary<string, int> insertionIndices)
    {
        var layerEnum = webbing.IsOuter ? WebbingVisualLayers.Outer : WebbingVisualLayers.Base;
        var renderKey = $"ghosthum-webbing-{webbing.BookmarkKey}-{layerEnum}";
        var layer = new PrototypeLayerData
        {
            RsiPath = webbing.Sprite.ToString(),
            State = webbing.State,
            Visible = true,
        };

        if (!CanApplyLayer(layer))
            return;

        var index = ResolveLayerIndex((ent.Owner, ent.Comp1), webbing.BookmarkKey, renderKey, insertionIndices);
        _sprite.LayerSetData((ent.Owner, ent.Comp1), index, layer);
        ent.Comp2.RenderedLayers.Add(renderKey);
    }

    private void AddHeldItemLayers(
        Entity<SpriteComponent, GhostHumanoidAppearanceVisualsComponent> ent,
        GhostHeldItemSnapshot snapshot,
        Dictionary<string, int> insertionIndices)
    {
        if (snapshot.PrototypeId is not { } protoId)
            return;

        var data = GetItemData(protoId);
        if (data == null)
            return;

        var effectiveHeldPrefix = snapshot.HeldPrefix ?? data.HeldPrefix;

        var rsiPath = snapshot.ItemRsiPath?.ToString() ?? data.RsiPath;

        var locationKey = snapshot.Location.ToString().ToLowerInvariant();
        List<PrototypeLayerData> layers;
        if (data.InhandVisuals.TryGetValue(snapshot.Location, out var explicitLayers))
        {
            layers = explicitLayers;
        }
        else if (rsiPath != null)
        {
            var defaultKey = $"inhand-{locationKey}";
            var state = effectiveHeldPrefix == null ? defaultKey : $"{effectiveHeldPrefix}-{defaultKey}";
            layers = new()
            {
                new PrototypeLayerData
                {
                    RsiPath = rsiPath,
                    State = state,
                    MapKeys = new() { state },
                },
            };
        }
        else
        {
            return;
        }

        var defaultRenderKey = $"inhand-{locationKey}";
        var i = 0;
        foreach (var layer in layers)
        {
            var layerCopy = _serialization.CreateCopy(layer, notNullableOverride: true);
            if (string.IsNullOrWhiteSpace(layerCopy.RsiPath))
                layerCopy.RsiPath = rsiPath;

            if (!CanApplyLayer(layerCopy))
            {
                i++;
                continue;
            }

            var key = layerCopy.MapKeys?.FirstOrDefault() ?? (i == 0 ? defaultRenderKey : $"{defaultRenderKey}-{i}");
            layerCopy.MapKeys = null;
            var renderKey = $"ghosthum-inhand-{snapshot.Location}-{key}";

            var index = ResolveLayerIndex((ent.Owner, ent.Comp1), null, renderKey, insertionIndices);
            _sprite.LayerSetData((ent.Owner, ent.Comp1), index, layerCopy);
            ent.Comp2.RenderedLayers.Add(renderKey);

            if (snapshot.Displacement != null &&
                _displacement.TryAddDisplacement(snapshot.Displacement, (ent.Owner, ent.Comp1), index, renderKey, out var dispKey))
            {
                ent.Comp2.RenderedLayers.Add(dispKey);
            }

            i++;
        }
    }

    private CachedClothingData? GetClothingData(EntProtoId protoId)
    {
        if (_clothingCache.TryGetValue(protoId, out var cached))
            return cached;

        if (!_prototype.TryIndex(protoId, out var prototype) ||
            !prototype.TryComp(out ClothingComponent? clothing, _compFactory))
        {
            _clothingCache[protoId] = null;
            return null;
        }

        var rsi = GetPrototypeRsi(prototype, clothing.RsiPath);
        var data = new CachedClothingData
        {
            RsiPath = rsi?.Path.ToString(),
            Rsi = rsi,
            ClothingVisuals = clothing.ClothingVisuals,
            EquippedPrefix = clothing.EquippedPrefix,
            EquippedState = clothing.EquippedState,
        };

        _clothingCache[protoId] = data;
        return data;
    }

    private CachedItemData? GetItemData(EntProtoId protoId)
    {
        if (_itemCache.TryGetValue(protoId, out var cached))
            return cached;

        if (!_prototype.TryIndex(protoId, out var prototype) ||
            !prototype.TryComp(out ItemComponent? item, _compFactory))
        {
            _itemCache[protoId] = null;
            return null;
        }

        var rsi = GetPrototypeRsi(prototype, item.RsiPath);
        var data = new CachedItemData
        {
            RsiPath = rsi?.Path.ToString(),
            Rsi = rsi,
            InhandVisuals = item.InhandVisuals,
            HeldPrefix = item.HeldPrefix,
        };

        _itemCache[protoId] = data;
        return data;
    }

    private RSI? GetPrototypeRsi(EntityPrototype prototype, string? rsiPath)
    {
        if (rsiPath != null &&
            _resourceCache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / rsiPath, out var res))
        {
            return res.RSI;
        }

        return prototype.TryComp(out SpriteComponent? sprite, _compFactory) ? sprite.BaseRSI : null;
    }

    private static bool TryResolveEquippedVisuals(
        Dictionary<string, List<PrototypeLayerData>> clothingVisuals,
        string? equippedPrefix,
        string? equippedState,
        string slot,
        string? speciesId,
        string? rsiPath,
        RSI? rsi,
        [NotNullWhen(true)] out List<PrototypeLayerData>? layers)
    {
        if (speciesId != null && clothingVisuals.TryGetValue($"{slot}-{speciesId}", out layers))
            return true;

        if (clothingVisuals.TryGetValue(slot, out layers))
            return true;

        layers = null;
        if (string.IsNullOrWhiteSpace(rsiPath) || rsi == null)
            return false;

        var correctedSlot = EquippedStateSlotMap.GetValueOrDefault(slot, slot);
        var state = $"equipped-{correctedSlot}";

        if (!string.IsNullOrEmpty(equippedPrefix))
            state = $"{equippedPrefix}-equipped-{correctedSlot}";

        if (equippedState != null)
            state = equippedState;

        if (speciesId != null && rsi.TryGetState($"{state}-{speciesId}", out _))
            state = $"{state}-{speciesId}";
        else if (!rsi.TryGetState(state, out _))
            return false;

        layers = new()
        {
            new PrototypeLayerData
            {
                RsiPath = rsiPath,
                State = state,
            },
        };

        return true;
    }

    private bool CanApplyLayer(PrototypeLayerData layer, RSI? knownRsi = null)
    {
        if (string.IsNullOrWhiteSpace(layer.State))
            return true;

        var rsi = knownRsi;
        if (rsi == null)
        {
            if (string.IsNullOrWhiteSpace(layer.RsiPath))
                return false;

            if (!_resourceCache.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / layer.RsiPath, out var res))
                return false;

            rsi = res.RSI;
        }

        return rsi.TryGetState(layer.State, out _);
    }

    private int ResolveLayerIndex(
        Entity<SpriteComponent> sprite,
        string? bookmarkKey,
        string renderKey,
        Dictionary<string, int> insertionIndices)
    {
        Entity<SpriteComponent?> spriteEnt = (sprite.Owner, sprite.Comp);
        if (bookmarkKey == null ||
            !_sprite.LayerMapTryGet(spriteEnt, bookmarkKey, out var bookmarkIndex, false))
        {
            return _sprite.LayerMapReserve(spriteEnt, renderKey);
        }

        var index = insertionIndices.TryGetValue(bookmarkKey, out var currentIndex)
            ? currentIndex + 1
            : bookmarkIndex + 1;

        _sprite.AddBlankLayer(sprite, index);
        _sprite.LayerMapRemove(spriteEnt, renderKey);
        _sprite.LayerMapSet(spriteEnt, renderKey, index);
        insertionIndices[bookmarkKey] = index;
        return index;
    }

    private void EnsureTemplateLayers(Entity<SpriteComponent> ent)
    {
        Entity<SpriteComponent?> spriteEnt = (ent.Owner, ent.Comp);
        foreach (var key in TemplateLayers)
        {
            var index = key switch
            {
                Enum enumKey => _sprite.LayerMapReserve(spriteEnt, enumKey),
                string stringKey => _sprite.LayerMapReserve(spriteEnt, stringKey),
                _ => throw new ArgumentOutOfRangeException(nameof(key)),
            };

            _sprite.LayerSetVisible(spriteEnt, index, false);
        }
    }

    private void OnAppearanceShutdown(Entity<GhostHumanoidAppearanceComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp(ent, out SpriteComponent? sprite) ||
            !TryComp(ent, out GhostHumanoidAppearanceVisualsComponent? visuals))
        {
            return;
        }

        ClearLayers((ent.Owner, sprite, visuals));

        if (visuals.OriginalScale is { } originalScale)
            _sprite.SetScale((ent.Owner, sprite), originalScale);

        if (sprite.AllLayers.Any())
            _sprite.LayerSetVisible((ent.Owner, sprite), 0, true);

        RemCompDeferred<GhostHumanoidAppearanceVisualsComponent>(ent);
    }

    private void ClearLayers(Entity<SpriteComponent, GhostHumanoidAppearanceVisualsComponent> ent)
    {
        foreach (var key in ent.Comp2.RenderedLayers)
        {
            _sprite.RemoveLayer((ent.Owner, ent.Comp1), key, false);
        }

        ent.Comp2.RenderedLayers.Clear();
    }

    private sealed class CachedClothingData
    {
        public string? RsiPath;
        public RSI? Rsi;
        public Dictionary<string, List<PrototypeLayerData>> ClothingVisuals = new();
        public string? EquippedPrefix;
        public string? EquippedState;
    }

    private sealed class CachedItemData
    {
        public string? RsiPath;
        public RSI? Rsi;
        public Dictionary<HandLocation, List<PrototypeLayerData>> InhandVisuals = new();
        public string? HeldPrefix;
    }
}
