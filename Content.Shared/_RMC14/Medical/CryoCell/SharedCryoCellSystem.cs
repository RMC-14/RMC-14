using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Movement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Medical.CryoCell;

public abstract partial class SharedCryoCellSystem : EntitySystem
{
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private RMCMovementSystem _rmcMovement = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CryoCellComponent, ComponentInit>(OnCryoCellInit);
        SubscribeLocalEvent<CryoCellComponent, PowerChangedEvent>(OnCryoCellPower);
        SubscribeLocalEvent<CryoCellComponent, EntInsertedIntoContainerMessage>(OnCryoCellEntInserted);
        SubscribeLocalEvent<CryoCellComponent, EntRemovedFromContainerMessage>(OnCryoCellEntRemoved);
        SubscribeLocalEvent<CryoCellComponent, ActivatableUIOpenAttemptEvent>(OnCryoCellUIOpenAttempt);
        SubscribeLocalEvent<CryoCellComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAltVerbs);

        SubscribeLocalEvent<InsideCryoCellComponent, MoveInputEvent>(OnInsideCryoCellMoveInput);
    }

    private void OnCryoCellInit(Entity<CryoCellComponent> cryoCell, ref ComponentInit args)
    {
        _container.EnsureContainer<ContainerSlot>(cryoCell, cryoCell.Comp.OccupantSlot);
        _container.EnsureContainer<ContainerSlot>(cryoCell, cryoCell.Comp.BeakerSlot);
        UpdateCryoCellVisuals(cryoCell);
    }

    private void OnCryoCellPower(Entity<CryoCellComponent> cryoCell, ref PowerChangedEvent args)
    {
        if (!args.Powered)
            _ui.CloseUi(cryoCell.Owner, CryoCellUIKey.Key);

        UpdateCryoCellVisuals(cryoCell, args.Powered);
    }

    private void OnCryoCellEntInserted(Entity<CryoCellComponent> cryoCell, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != cryoCell.Comp.OccupantSlot)
            return;

        cryoCell.Comp.Occupant = args.Entity;

        Dirty(cryoCell);
        UpdateCryoCellVisuals(cryoCell);

        if (!_timing.ApplyingState)
            EnsureComp<InsideCryoCellComponent>(args.Entity).Chamber = cryoCell;
    }

    private void OnCryoCellEntRemoved(Entity<CryoCellComponent> cryoCell, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != cryoCell.Comp.OccupantSlot)
            return;

        if (cryoCell.Comp.Occupant == args.Entity)
        {
            cryoCell.Comp.Occupant = null;
            Dirty(cryoCell);
        }

        UpdateCryoCellVisuals(cryoCell);
        RemCompDeferred<InsideCryoCellComponent>(args.Entity);
        _rmcMovement.SuppressCollisionOnExit(args.Entity, cryoCell.Owner);
    }

    private void OnCryoCellUIOpenAttempt(Entity<CryoCellComponent> cryoCell, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (cryoCell.Comp.Occupant == args.User)
            args.Cancel();
    }

    private void OnGetAltVerbs(Entity<CryoCellComponent> cryoCell, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (cryoCell.Comp.Occupant is not { } occupant)
            return;

        if (args.User == occupant)
        {
            if (_mobState.IsIncapacitated(occupant))
                return;

            var canInteract = args.CanInteract;
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("rmc-cryo-cell-verb-eject-inside"),
                Category = VerbCategory.Eject,
                Act = () =>
                {
                    if (!canInteract)
                    {
                        EjectOccupant(cryoCell, occupant);
                        return;
                    }

                    if (_ui.IsUiOpen(cryoCell.Owner, CryoCellEjectConfirmationUIKey.Key, occupant))
                        return;

                    _ui.OpenUi(cryoCell.Owner, CryoCellEjectConfirmationUIKey.Key, occupant);
                }
            });

            return;
        }

        if (!args.CanInteract || !args.CanAccess)
            return;

        // Outside user gets normal eject
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("rmc-cryo-cell-verb-eject-outside"),
            Category = VerbCategory.Eject,
            Act = () => EjectOccupant(cryoCell, occupant)
        });
    }

    private void OnInsideCryoCellMoveInput(Entity<InsideCryoCellComponent> ent, ref MoveInputEvent args)
    {
        if (!args.HasDirectionalMovement)
            return;

        if (_timing.ApplyingState)
            return;

        if (ent.Comp.Chamber is not { } cellId)
            return;

        if (_mobState.IsIncapacitated(ent))
            return;

        if (_ui.IsUiOpen(cellId, CryoCellEjectConfirmationUIKey.Key, ent.Owner))
            return;

        _ui.OpenUi(cellId, CryoCellEjectConfirmationUIKey.Key, ent.Owner);
    }

    protected void EjectOccupant(Entity<CryoCellComponent> cryoCell, EntityUid occupant, bool dead = false, bool isAutoEject = false)
    {
        if (!_container.TryGetContainer(cryoCell, cryoCell.Comp.OccupantSlot, out var container))
            return;

        _container.Remove(occupant, container);

        if (_net.IsServer)
            _audio.PlayPvs(cryoCell.Comp.EjectSound, cryoCell);

        if (isAutoEject)
        {
            cryoCell.Comp.IsPoweredOn = false;
            if (cryoCell.Comp.ReleaseNotice)
            {
                var areaName = _area.GetAreaName(cryoCell);
                var reason = dead
                    ? Loc.GetString("rmc-cryo-cell-auto-eject-reason-dead")
                    : Loc.GetString("rmc-cryo-cell-auto-eject-reason-recovery");

                var announce = Loc.GetString("rmc-cryo-cell-auto-eject-reason-release",
                    ("occupant", Name(occupant)),
                    ("cryoCell", cryoCell.Owner),
                    ("area", areaName),
                    ("reason", reason));
                _marineAnnounce.AnnounceRadio(cryoCell, announce, cryoCell.Comp.ReleaseNoticeRadioChannel);
            }
        }

        Dirty(cryoCell);
        UpdateCryoCellVisuals(cryoCell);
    }

    protected void CryoPopupAndSound(Entity<CryoCellComponent> cryoCell, string msg, bool silent = false, bool warningSound = false)
    {
        if (_net.IsClient)
            return;

        if (silent)
            return;

        if (warningSound)
        {
            _audio.PlayPvs(cryoCell.Comp.BeepBeep, cryoCell);
            _popup.PopupEntity(Loc.GetString("rmc-cryo-cell-popup-beep", ("cryoCell", cryoCell.Owner), ("msg", msg)), cryoCell, PopupType.MediumCaution);
        }
        else
        {
            _audio.PlayPvs(cryoCell.Comp.Ping, cryoCell);
            _popup.PopupEntity(Loc.GetString("rmc-cryo-cell-popup-ping", ("cryoCell", cryoCell.Owner), ("msg", msg)), cryoCell, PopupType.Medium);
        }
    }

    protected void UpdateCryoCellVisuals(Entity<CryoCellComponent> cryoCell, bool? powered = null)
    {
        if (!TryComp<AppearanceComponent>(cryoCell, out var appearance))
            return;

        var isOn = cryoCell.Comp.IsPoweredOn && (powered ?? true);
        var hasOccupant = cryoCell.Comp.Occupant != null;

        if (_light.TryGetLight(cryoCell.Owner, out var light))
            _light.SetEnabled(cryoCell.Owner, isOn && hasOccupant, light);

        var newState = (isOn, hasOccupant) switch
        {
            (true, false) => CryoCellVisualState.OnEmpty,
            (true, true) => CryoCellVisualState.OnOccupied,
            (false, false) => CryoCellVisualState.OffEmpty,
            (false, true) => CryoCellVisualState.OffOccupied,
        };

        if (_appearance.TryGetData<CryoCellVisualState>(cryoCell.Owner, CryoCellVisuals.State, out var oldState, appearance) &&
            oldState == newState)
        {
            return;
        }

        _appearance.SetData(cryoCell, CryoCellVisuals.State, newState);
    }
}
