using Content.Shared._RMC14.Dropship.AttachmentPoint;
using Content.Shared._RMC14.Dropship.Utility.Components;
using Content.Shared._RMC14.Dropship.Utility.Events;
using Content.Shared._RMC14.Medical.MedevacStretcher;
using Content.Shared.Coordinates;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Timing;
using Robust.Shared.Network;

namespace Content.Shared._RMC14.Dropship.Utility.Systems;

public abstract partial class SharedMedevacSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private DropshipUtilitySystem _dropshipUtility = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MedevacStretcherSystem _stretcher = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MedevacComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MedevacComponent, InteractHandEvent>(OnInteract);
    }

    private void OnMapInit(Entity<MedevacComponent> ent, ref MapInitEvent args)
    {
        _useDelay.SetLength(ent.Owner, ent.Comp.DelayLength, MedevacComponent.AnimationDelay);
    }

    private void OnInteract(Entity<MedevacComponent> ent, ref InteractHandEvent args)
    {
        // This component should only be called via the utility attachement point passing the
        // InteractHandEvent. Direct intraction with this component should be ignored
        if (args.Target == ent.Owner)
            return;

        if (ent.Comp.Target != null)
            return;

        if (!TryComp(ent.Owner, out DropshipUtilityComponent? utilComp) ||
            !HasComp<DropshipUtilityPointComponent>(args.Target))
        {
            return;
        }

        var targetCoord = ent.Owner.ToCoordinates();
        if (utilComp.Target is not { } target)
        {
            if (_net.IsServer)
                _popup.PopupCoordinates(Loc.GetString("rmc-medevac-no-target"), targetCoord, args.User);

            return;
        }

        var dropshipUtilEnt = new Entity<DropshipUtilityComponent>(ent.Owner, utilComp);
        if (!_dropshipUtility.IsActivatable(dropshipUtilEnt, args.User, out var popup))
        {
            if (_net.IsServer)
                _popup.PopupCoordinates(popup, targetCoord, args.User);

            return;
        }

        var ev = new PrepareMedevacEvent(GetNetEntity(args.Target));
        RaiseLocalEvent(target, ev);
        if (!ev.ReadyForMedevac)
        {
            if (_net.IsServer)
                _popup.PopupCoordinates(Loc.GetString("rmc-medevac-stretcher-failure"), targetCoord, args.User);

            return;
        }

        _appearance.SetData(args.Target, DropshipUtilityVisuals.State, MedevacComponent.AnimationState);
        _useDelay.TryResetDelay(ent.Owner, id: MedevacComponent.AnimationDelay);
        ent.Comp.Target = GetNetEntity(target);
        Dirty(ent);
    }

    private void AfterMedevac(Entity<MedevacComponent> ent)
    {
        var target = ent.Comp.Target;
        ent.Comp.Target = null;
        Dirty(ent);

        if (!TryComp(ent.Owner, out DropshipUtilityComponent? utilComp))
            return;

        if (TryComp(ent, out DropshipAttachedSpriteComponent? sprite) &&
            sprite.Sprite != null &&
            utilComp.AttachmentPoint is { } point)
        {
            _appearance.SetData(point, DropshipUtilityVisuals.State, sprite.Sprite.RsiState);
        }

        if (!TryGetEntity(target, out var stretcher) || !TryComp(stretcher, out MedevacStretcherComponent? stretcherComp))
            return;

        if (_stretcher.TryMedevac((stretcher.Value, stretcherComp), ent.Owner))
        {
            _dropshipUtility.ResetActivationCooldown((ent.Owner, utilComp));
        }
        else
        {
            var ev = new MedevacFailedEvent();
            RaiseLocalEvent(stretcher.Value, ref ev);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        var query = AllEntityQuery<MedevacComponent, UseDelayComponent>();
        while (query.MoveNext(out var ent, out var medevac, out var delay))
        {
            if (medevac.Target != null && !_useDelay.IsDelayed((ent, delay), MedevacComponent.AnimationDelay))
                AfterMedevac((ent, medevac));
        }
    }
}

[ByRefEvent]
public record struct MedevacFailedEvent;
