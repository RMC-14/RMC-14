using Content.Shared._RMC14.Weather;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Placement;

namespace Content.Client._RMC14.Weather;

public sealed class RMCWeatherSirenVisualsSystem : EntitySystem
{
    [Dependency] private readonly IPlacementManager _placement = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCWeatherSirenComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<RMCWeatherSirenComponent, MoveEvent>(OnMove);
        _placement.DirectionChanged += OnPlacementDirectionChanged;
    }

    public override void Shutdown()
    {
        _placement.DirectionChanged -= OnPlacementDirectionChanged;
        base.Shutdown();
    }

    private void OnStartup(Entity<RMCWeatherSirenComponent> ent, ref ComponentStartup args)
    {
        var xform = Transform(ent);
        var rotation = xform.LocalRotation;

        // The placement preview starts in nullspace before the placement manager stores its entity.
        if (xform.ParentUid == EntityUid.Invalid &&
            _placement is PlacementManager { IsActive: true, CurrentPlacementOverlayEntity: null } placement &&
            MetaData(ent).EntityPrototype == placement.CurrentPrototype)
        {
            rotation = placement.Direction.ToAngle();
        }

        UpdateOffset(ent, rotation);
    }

    private void OnMove(Entity<RMCWeatherSirenComponent> ent, ref MoveEvent args)
    {
        if (args.NewRotation != args.OldRotation)
            UpdateOffset(ent, args.NewRotation);
    }

    private void OnPlacementDirectionChanged(object? sender, EventArgs args)
    {
        if (_placement is PlacementManager { CurrentPlacementOverlayEntity: { } uid } placement &&
            TryComp<RMCWeatherSirenComponent>(uid, out var siren))
        {
            UpdateOffset((uid, siren), placement.Direction.ToAngle());
        }
    }

    private void UpdateOffset(Entity<RMCWeatherSirenComponent> ent, Angle rotation)
    {
        if (ent.Comp.SpriteOffsets.Count == 0 || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var gridOffset = ent.Comp.SpriteOffsets.GetValueOrDefault(rotation.GetCardinalDir()) / EyeManager.PixelsPerMeter;
        _sprite.SetOffset((ent, sprite), (-rotation).RotateVec(gridOffset));
    }
}
