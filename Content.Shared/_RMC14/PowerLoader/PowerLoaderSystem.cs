using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Dropship.AttachmentPoint;
using Content.Shared._RMC14.Dropship.ElectronicSystem;
using Content.Shared._RMC14.Dropship.Fabricator;
using Content.Shared._RMC14.Dropship.Utility.Components;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.PayloadDeployment.Components;
using Content.Shared._RMC14.PowerLoader.Events;
using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Coordinates;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Foldable;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using static Content.Shared.Interaction.SharedInteractionSystem;
using static Content.Shared.Physics.CollisionGroup;
using DropshipUtilityComponent = Content.Shared._RMC14.Dropship.Utility.Components.DropshipUtilityComponent;

namespace Content.Shared._RMC14.PowerLoader;

public sealed partial class PowerLoaderSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedDropshipSystem _dropship = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private RMCMapSystem _rmcMap = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVirtualItemSystem _virtualItem = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly EntProtoId DefaultHandVisual = "RMCVirtualDropshipGearRight";

    private EntityQuery<PowerLoaderGrabbableComponent> _powerLoaderGrabbableQuery;

    public override void Initialize()
    {
        _powerLoaderGrabbableQuery = GetEntityQuery<PowerLoaderGrabbableComponent>();

        SubscribeLocalEvent<ItemComponent, AfterInteractEvent>(OnItemAfterInteract,
            before: [typeof(DeployFoldableSystem)]);

        SubscribeLocalEvent<PowerLoaderComponent, MapInitEvent>(OnPowerLoaderMapInit);
        SubscribeLocalEvent<PowerLoaderComponent, ComponentRemove>(OnPowerLoaderRemove);
        SubscribeLocalEvent<PowerLoaderComponent, EntityTerminatingEvent>(OnPowerLoaderTerminating);
        SubscribeLocalEvent<PowerLoaderComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<PowerLoaderComponent, StrapAttemptEvent>(OnStrapAttempt);
        SubscribeLocalEvent<PowerLoaderComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<PowerLoaderComponent, UnstrappedEvent>(OnUnstrapped);
        SubscribeLocalEvent<PowerLoaderComponent, PowerLoaderGrabDoAfterEvent>(OnGrabDoAfter);
        SubscribeLocalEvent<PowerLoaderComponent, GetUsedEntityEvent>(OnGetUsedEntity, after: new[] { typeof(SharedHandsSystem) });
        SubscribeLocalEvent<PowerLoaderComponent, UserActivateInWorldEvent>(OnUserGrab);
        SubscribeLocalEvent<PowerLoaderComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<PowerLoaderComponent, DidEquipHandEvent>(OnHandsChanged);
        SubscribeLocalEvent<PowerLoaderComponent, DidUnequipHandEvent>(OnHandsChanged);

        SubscribeLocalEvent<PowerLoaderGrabbableComponent, PickupAttemptEvent>(OnGrabbablePickupAttempt);
        SubscribeLocalEvent<PowerLoaderGrabbableComponent, GettingPickedUpAttemptEvent>(OnGrabbableGettingPickedUpAttempt);
        SubscribeLocalEvent<PowerLoaderGrabbableComponent, AfterInteractEvent>(OnGrabbableAfterInteract,
            before: [typeof(DeployFoldableSystem)]);
        SubscribeLocalEvent<PowerLoaderGrabbableComponent, CombatModeShouldHandInteractEvent>(OnGrababbleShouldInteract);
        SubscribeLocalEvent<PowerLoaderGrabbableComponent, BeforeRangedInteractEvent>(OnGrabbableBeforeRangedInteract);

        // Detach events and doAfters
        SubscribeLocalEvent<DropshipWeaponPointComponent, ActivateInWorldEvent>(OnPointActivateInWorld);
        SubscribeLocalEvent<DropshipUtilityPointComponent, ActivateInWorldEvent>(OnPointActivateInWorld);
        SubscribeLocalEvent<DropshipEnginePointComponent, ActivateInWorldEvent>(OnEngineActivateInWorld);
        SubscribeLocalEvent<DropshipElectronicSystemPointComponent, ActivateInWorldEvent>(OnEngineActivateInWorld);

        SubscribeLocalEvent<DropshipWeaponPointComponent, DropshipDetachDoAfterEvent>(OnDropshipDetach);
        SubscribeLocalEvent<DropshipUtilityPointComponent, DropshipDetachDoAfterEvent>(OnDropshipDetach);
        SubscribeLocalEvent<DropshipEnginePointComponent, DropshipDetachDoAfterEvent>(OnEngineDetach);
        SubscribeLocalEvent<DropshipElectronicSystemPointComponent, DropshipDetachDoAfterEvent>(OnEngineDetach);

        // Attach events and doAfters
        SubscribeLocalEvent<DropshipWeaponPointComponent, GetAttachmentSlotEvent>(OnGetSlot);
        SubscribeLocalEvent<DropshipUtilityPointComponent, GetAttachmentSlotEvent>(OnGetSlot);
        SubscribeLocalEvent<DropshipEnginePointComponent, GetAttachmentSlotEvent>(OnGetSlot);
        SubscribeLocalEvent<DropshipElectronicSystemPointComponent, GetAttachmentSlotEvent>(OnGetSlot);

        SubscribeLocalEvent<DropshipWeaponPointComponent, DropshipAttachDoAfterEvent>(OnDropshipAttach);
        SubscribeLocalEvent<DropshipUtilityPointComponent, DropshipAttachDoAfterEvent>(OnDropshipAttach);
        SubscribeLocalEvent<DropshipEnginePointComponent, DropshipAttachDoAfterEvent>(OnDropshipAttach);
        SubscribeLocalEvent<DropshipElectronicSystemPointComponent, DropshipAttachDoAfterEvent>(OnDropshipAttach);

        SubscribeLocalEvent<DropshipFabricatorPrintableComponent, PowerLoaderInteractEvent>(OnDropshipPartPowerLoaderInteract);

        SubscribeLocalEvent<ActivePowerLoaderPilotComponent, PreventCollideEvent>(OnActivePilotPreventCollide);
        SubscribeLocalEvent<ActivePowerLoaderPilotComponent, KnockedDownEvent>(OnActivePilotStunned);
        SubscribeLocalEvent<ActivePowerLoaderPilotComponent, StunnedEvent>(OnActivePilotStunned);
        SubscribeLocalEvent<ActivePowerLoaderPilotComponent, MobStateChangedEvent>(OnActivePilotMobStateChanged);

        SubscribeLocalEvent<DropshipWeaponPointComponent, EntRemovedFromContainerMessage>(OnWeaponPointContainerChanged);
        SubscribeLocalEvent<DropshipUtilityPointComponent, EntRemovedFromContainerMessage>(OnUtilityPointContainerChanged);
        SubscribeLocalEvent<DropshipEnginePointComponent, EntRemovedFromContainerMessage>(OnEnginePointContainerChanged);
        SubscribeLocalEvent<DropshipElectronicSystemPointComponent, EntRemovedFromContainerMessage>(OnElectronicPointContainerChanged);

        SubscribeLocalEvent<ActivePowerLoaderPilotComponent, CatchAttemptEvent>(OnPowerLoaderPilotCatchAttempt);

        SubscribeLocalEvent<PowerLoaderComponent, BeforeMeltedEvent>(PowerLoaderBeforeMelted);
    }

    private void OnItemAfterInteract(Entity<ItemComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled)
            return;

        if (_powerLoaderGrabbableQuery.HasComp(ent))
            return;

        if (!_container.TryGetContainingContainer(ent.Owner, out var container) ||
            !TryComp(container.Owner, out PowerLoaderComponent? loader) ||
            !TryComp(container.Owner, out HandsComponent? hands) ||
            _hands.EnumerateHeld((container.Owner, hands)).All(held => held != ent.Owner))
        {
            return;
        }

        if (TryDropLoaderHeld((container.Owner, loader), args.ClickLocation, args.Used))
            args.Handled = true;
    }

    private void OnPowerLoaderMapInit(Entity<PowerLoaderComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<Container>(ent, ent.Comp.VirtualContainerId);
    }

    private void OnPowerLoaderRemove(Entity<PowerLoaderComponent> ent, ref ComponentRemove args)
    {
        RemoveLoader(ent);
    }

    private void OnPowerLoaderTerminating(Entity<PowerLoaderComponent> ent, ref EntityTerminatingEvent args)
    {
        RemoveLoader(ent);
    }

    private void OnRefreshSpeed(Entity<PowerLoaderComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (!TryComp(ent, out StrapComponent? strap))
            return;

        var highestSkill = 0;
        foreach (var buckled in strap.BuckledEntities)
        {
            var skill = _skills.GetSkill(buckled, ent.Comp.SpeedSkill);
            if (skill > highestSkill)
                highestSkill = skill;
        }

        if (highestSkill <= 0)
            return;

        var speed = ent.Comp.SpeedPerSkill * highestSkill;
        args.ModifySpeed(speed, speed);
    }

    private void OnStrapAttempt(Entity<PowerLoaderComponent> ent, ref StrapAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var buckle = args.Buckle;
        if (!_skills.HasSkills(buckle.Owner, ent.Comp.Skills))
        {
            if (args.Popup)
                _popup.PopupClient(Loc.GetString("rmc-skills-cant-operate", ("target", ent)), buckle, args.User);

            args.Cancelled = true;
            return;
        }

        if (_hands.CountFreeHands(buckle.Owner) < 2)
        {
            if (args.Popup)
                _popup.PopupClient(Loc.GetString("rmc-power-loader-hands-occupied", ("mech", ent)), buckle, args.User);

            args.Cancelled = true;
        }
    }

    private void OnStrapped(Entity<PowerLoaderComponent> ent, ref StrappedEvent args)
    {
        var buckle = args.Buckle;
        var relay = EnsureComp<InteractionRelayComponent>(buckle);
        EnsureComp<ActivePowerLoaderPilotComponent>(buckle);

        _mover.SetRelay(buckle, ent);
        _interaction.SetRelay(buckle, ent, relay);
        _movementSpeed.RefreshMovementSpeedModifiers(ent);
        SyncHands(ent);
    }

    private void OnUnstrapped(Entity<PowerLoaderComponent> ent, ref UnstrappedEvent args)
    {
        var buckle = args.Buckle;
        RemCompDeferred<ActivePowerLoaderPilotComponent>(buckle);
        RemCompDeferred<RelayInputMoverComponent>(buckle);
        RemCompDeferred<InteractionRelayComponent>(buckle);

        _movementSpeed.RefreshMovementSpeedModifiers(ent);
        DeleteVirtuals(ent, buckle);

        if (ent.Comp.DoAfter != null && _doAfter.IsRunning(ent.Comp.DoAfter.Id))
            _doAfter.Cancel(ent.Comp.DoAfter.Id);
    }

    private void OnGrabDoAfter(Entity<PowerLoaderComponent> ent, ref PowerLoaderGrabDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        PickUp(ent, target);
    }

    private void OnGetUsedEntity(Entity<PowerLoaderComponent> ent, ref GetUsedEntityEvent args)
    {
        args.Used = null;
        foreach (var buckled in GetBuckled(ent))
        {
            if (!TryComp(buckled, out HandsComponent? hands))
                continue;

            if (!_hands.TryGetActiveItem((buckled, hands), out var held) ||
                !TryComp(held, out VirtualItemComponent? virtualItem) ||
                !TryComp(virtualItem.BlockingEntity, out PowerLoaderVirtualItemComponent? item))
            {
                continue;
            }

            foreach (var contained in _hands.EnumerateHeld(ent.Owner))
            {
                if (contained == item.Grabbed)
                {
                    args.Used = item.Grabbed;
                    return;
                }
            }

            args.Used = null;
            break;
        }
    }

    private void OnUserGrab(Entity<PowerLoaderComponent> ent, ref UserActivateInWorldEvent args)
    {
        if (!TryComp(ent, out StrapComponent? strap))
            return;

        var grab = new PowerLoaderGrabEvent(ent, args.Target, strap.BuckledEntities);
        RaiseLocalEvent(args.Target, ref grab);

        if (grab.ToGrab != null)
        {
            PickUp(ent, grab.ToGrab.Value);
            return;
        }

        if (!CanPickupPopup(ent, args.Target, out var delay))
            return;

        var ev = new PowerLoaderGrabDoAfterEvent();
        var doAfter = new DoAfterArgs(EntityManager, ent, delay, ev, ent, args.Target)
        {
            BreakOnMove = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
            DistanceThreshold = 2.5f,
            RootEntity = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            ent.Comp.DoAfter = ev.DoAfter;
    }

    private void OnDestruction(Entity<PowerLoaderComponent> ent, ref DestructionEventArgs args)
    {
        var held = _hands.EnumerateHeld(ent.Owner).ToList();
        foreach (var item in held)
        {
            _hands.TryDrop(ent.Owner, item);
        }
    }

    private void OnHandsChanged<T>(Entity<PowerLoaderComponent> ent, ref T args)
    {
        SyncHands(ent);
    }

    private void OnPointActivateInWorld(Entity<DropshipWeaponPointComponent> ent, ref ActivateInWorldEvent args)
    {
        if (!TryComp(args.User, out PowerLoaderComponent? loader))
            return;

        args.Handled = true;

        var user = new Entity<PowerLoaderComponent?>(args.User, loader);
        var target = args.Target;
        ContainerSlot container;

        if (CanDetachPopup(ref user, ent, ent.Comp.AmmoContainerSlotId, false, out var ammoSlot) &&
            ammoSlot.ContainedEntity != null)
        {
            container = ammoSlot;
        }
        else if (CanDetachPopup(ref user, ent, ent.Comp.WeaponContainerSlotId, true, out var weaponSlot) &&
                 weaponSlot.ContainedEntity != null)
        {
            container = weaponSlot;
        }
        else
        {
            return;
        }

        StartPointDetach(ent, container, (user, loader), target);
    }

    private void OnPointActivateInWorld(Entity<DropshipUtilityPointComponent> ent, ref ActivateInWorldEvent args)
    {
        if (!TryComp(args.User, out PowerLoaderComponent? loader))
            return;

        var user = new Entity<PowerLoaderComponent?>(args.User, loader);
        ContainerSlot container;

        if (CanDetachPopup(ref user, ent, ent.Comp.DeployableContainerSlotId, false, out var deployableSlot) &&
            deployableSlot.ContainedEntity != null)
        {
            container = deployableSlot;
        }
        else if (CanDetachPopup(ref user, ent, ent.Comp.UtilitySlotId, true, out var weaponSlot) &&
                 weaponSlot.ContainedEntity != null)
        {
            container = weaponSlot;
        }
        else
        {
            return;
        }

        StartPointDetach(ent, container, (user, loader), args.Target);
    }

    private void OnEngineActivateInWorld(Entity<DropshipEnginePointComponent> ent, ref ActivateInWorldEvent args)
    {
        TryStartPointDetach(ent, ent.Comp.ContainerId, ref args);
    }

    private void OnEngineActivateInWorld(Entity<DropshipElectronicSystemPointComponent> ent, ref ActivateInWorldEvent args)
    {
        TryStartPointDetach(ent, ent.Comp.ContainerId, ref args);
    }

    private void OnGrabbablePickupAttempt(Entity<PowerLoaderGrabbableComponent> ent, ref PickupAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        // TODO RMC14 popup
        if (!HasComp<PowerLoaderComponent>(args.User))
            args.Cancel();
    }

    private void OnGrabbableGettingPickedUpAttempt(Entity<PowerLoaderGrabbableComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!HasComp<PowerLoaderComponent>(args.User))
            args.Cancel();
    }

    private void OnGrabbableAfterInteract(Entity<PowerLoaderGrabbableComponent> ent, ref AfterInteractEvent args)
    {
        if (TryDropLoaderHeld(args.User, args.ClickLocation, args.Used))
            args.Handled = true;
    }

    private void OnGetSlot(Entity<DropshipWeaponPointComponent> ent, ref GetAttachmentSlotEvent args)
    {
        var user = new Entity<PowerLoaderComponent?>(GetEntity(args.User), null);
        if (!TryGetEntity(args.Used, out var used))
            return;

        ContainerSlot? slot;
        if (args.BeingAttached)
        {
            args.CanUse = CanAttachPopup(ref user, ent, used.Value, out slot);
        }
        else
        {
            args.CanUse = CanDetachPopup(ref user, ent, ent.Comp.AmmoContainerSlotId, false, out slot) ||
                          CanDetachPopup(ref user, ent, ent.Comp.WeaponContainerSlotId, false, out slot);
        }

        if (slot != null)
            args.SlotId = slot.ID;
    }

    private void OnGetSlot(Entity<DropshipUtilityPointComponent> ent, ref GetAttachmentSlotEvent args)
    {
        var user = new Entity<PowerLoaderComponent?>(GetEntity(args.User), null);
        if (!TryGetEntity(args.Used, out var used))
            return;

        ContainerSlot? slot;
        if (args.BeingAttached)
        {
            args.CanUse = CanAttachPopup(ref user, ent, used.Value, out slot);
        }
        else
        {
            args.CanUse = CanDetachPopup(ref user, ent, ent.Comp.DeployableContainerSlotId, false, out slot) ||
                          CanDetachPopup(ref user, ent, ent.Comp.UtilitySlotId, false, out slot);
        }

        if (slot != null)
            args.SlotId = slot.ID;
    }

    private void OnGetSlot(Entity<DropshipEnginePointComponent> ent, ref GetAttachmentSlotEvent args)
    {
        TryGetSlot(ent, ent.Comp.ContainerId, ref args);
    }

    private void OnGetSlot(Entity<DropshipElectronicSystemPointComponent> ent, ref GetAttachmentSlotEvent args)
    {
        TryGetSlot(ent, ent.Comp.ContainerId, ref args);
    }

    private void OnDropshipAttach(Entity<DropshipWeaponPointComponent> ent, ref DropshipAttachDoAfterEvent args)
    {
        if (!TryGetPointContainer(args, out var user, out _, out var contained, out var slot))
            return;

        InsertPoint(user, contained, slot);
        SyncAppearance(ent.Owner);
    }

    private void OnDropshipAttach(Entity<DropshipUtilityPointComponent> ent, ref DropshipAttachDoAfterEvent args)
    {
        if (!TryGetPointContainer(args, out var user, out var container, out var contained, out var slot))
            return;

        if (TryComp(contained, out DropshipUtilityComponent? utilityComp))
            utilityComp.AttachmentPoint = container;

        InsertPoint(user, contained, slot);
        SyncAppearance(ent, ent.Comp.UtilitySlotId);
    }

    private void OnDropshipAttach(Entity<DropshipEnginePointComponent> ent, ref DropshipAttachDoAfterEvent args)
    {
        if (!TryGetPointContainer(args, out var user, out _, out var contained, out var slot))
            return;

        InsertPoint(user, contained, slot);
        SyncAppearance(ent, ent.Comp.ContainerId);
    }

    private void OnDropshipAttach(Entity<DropshipElectronicSystemPointComponent> ent, ref DropshipAttachDoAfterEvent args)
    {
        if (!TryGetPointContainer(args, out var user, out _, out var contained, out var slot))
            return;

        InsertPoint(user, contained, slot);
        SyncAppearance(ent, ent.Comp.ContainerId);
    }

    private void OnDropshipDetach(Entity<DropshipWeaponPointComponent> ent, ref DropshipDetachDoAfterEvent args)
    {
        if (!TryGetPointContainer(args, out var user, out _, out var contained, out var slot))
            return;

        _container.Remove(contained, slot);

        if (TryComp(contained, out DropshipAmmoComponent? ammo) &&
            ammo.Rounds < ammo.RoundsPerShot)
        {
            QueueDel(contained);

            var msg = Loc.GetString("rmc-power-loader-discard-empty", ("ammo", contained));
            foreach (var buckled in GetBuckled(user))
            {
                _popup.PopupClient(msg, buckled, PopupType.Medium);
            }
        }
        else
        {
            PickUp((user, user.Comp), contained);
            SyncHands((user, user.Comp));
        }

        SyncAppearance(ent.Owner);
    }

    private void OnDropshipDetach(Entity<DropshipUtilityPointComponent> ent, ref DropshipDetachDoAfterEvent args)
    {
        if (!TryGetPointContainer(args, out var user, out _, out var contained, out var slot))
            return;

        _container.Remove(contained, slot);

        if (TryComp(contained, out RMCOrbitalDeployableComponent? deployable))
        {
            if (deployable.RemainingDeployCount <= 0)
            {
                QueueDel(contained);

                var msg = Loc.GetString("rmc-power-loader-discard-empty", ("ammo", contained));
                foreach (var buckled in GetBuckled(user))
                {
                    _popup.PopupClient(msg, buckled, PopupType.Medium);
                }
            }
        }
        else
        {
            if (TryComp(contained, out DropshipUtilityComponent? utilityComp))
            {
                utilityComp.AttachmentPoint = null;

                var ev = new DropShipAttachmentDetachedEvent(contained);
                RaiseLocalEvent(slot.Owner, ref ev);
            }
        }

        PickUp((user, user.Comp), contained);
        SyncHands((user, user.Comp));
        SyncAppearance(ent, ent.Comp.UtilitySlotId);
    }

    private void OnEngineDetach(Entity<DropshipEnginePointComponent> ent, ref DropshipDetachDoAfterEvent args)
    {
        DetachPoint(ref args);
        SyncAppearance(ent, ent.Comp.ContainerId);
    }

    private void OnEngineDetach(Entity<DropshipElectronicSystemPointComponent> ent, ref DropshipDetachDoAfterEvent args)
    {
        DetachPoint(ref args);
        SyncAppearance(ent, ent.Comp.ContainerId);
    }

    private void OnGrababbleShouldInteract(Entity<PowerLoaderGrabbableComponent> ent, ref CombatModeShouldHandInteractEvent args)
    {
        if (!HasComp<PowerLoaderComponent>(args.User))
            args.Cancelled = true;
    }

    private void OnGrabbableBeforeRangedInteract(Entity<PowerLoaderGrabbableComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Target is not { } target)
            return;

        args.Handled = true;

        if (!_interaction.InRangeUnobstructed(args.User, target, 2f))
        {
            var msg = Loc.GetString("rmc-power-loader-too-far");
            foreach (var buckled in GetBuckled(args.User))
            {
                _popup.PopupClient(msg, args.User, buckled, PopupType.SmallCaution);
            }

            return;
        }

        var user = new Entity<PowerLoaderComponent?>(args.User, null);
        var used = args.Used;
        var powerLoaderEv = new PowerLoaderInteractEvent(args.User, target, args.Used, GetBuckled(args.User).ToList());
        RaiseLocalEvent(used, ref powerLoaderEv);
        if (powerLoaderEv.Handled)
            return;

        var slotEv = new GetAttachmentSlotEvent(GetNetEntity(user), GetNetEntity(used));
        RaiseLocalEvent(target, slotEv);
        if (string.IsNullOrWhiteSpace(slotEv.SlotId))
            return;

        var slot = _container.EnsureContainer<ContainerSlot>(target, slotEv.SlotId);

        if (!slotEv.CanUse)
            return;

        if (!TryComp(used, out PowerLoaderAttachableComponent? attachableComponent) ||
            !_tag.HasAnyTag(target, attachableComponent.AttachableTypes))
        {
            return;
        }

        var delayMultiplier = 1f;
        if (TryComp(args.User, out MovementRelayTargetComponent? relay))
            delayMultiplier = _skills.GetSkillDelayMultiplier(relay.Source, ent.Comp.AttachSkill);

        var delay = attachableComponent.AttachDelay * delayMultiplier;
        var ev = new DropshipAttachDoAfterEvent(GetNetEntity(target), GetNetEntity(used), slot.ID);
        var doAfter = new DoAfterArgs(EntityManager, user, delay, ev, target, target, used)
        {
            BreakOnMove = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
            DistanceThreshold = 2.5f,
            RootEntity = true,
        };
        if (_doAfter.TryStartDoAfter(doAfter) && TryComp<PowerLoaderComponent>(args.User, out var loader))
            loader.DoAfter = ev.DoAfter;
    }

    private void OnActivePilotPreventCollide(Entity<ActivePowerLoaderPilotComponent> ent, ref PreventCollideEvent args)
    {
        args.Cancelled = true;
    }

    private void OnActivePilotStunned<T>(Entity<ActivePowerLoaderPilotComponent> ent, ref T args)
    {
        RemovePilot(ent);
    }

    private void OnActivePilotMobStateChanged(Entity<ActivePowerLoaderPilotComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Critical || args.NewMobState == MobState.Dead)
            OnActivePilotStunned(ent, ref args);
    }

    private void OnDropshipPartPowerLoaderInteract(Entity<DropshipFabricatorPrintableComponent> ent, ref PowerLoaderInteractEvent args)
    {
        if (args.Handled)
            return;

        if (!TryComp(args.Target, out DropshipFabricatorComponent? fabricator) ||
            !HasComp<DropshipFabricatorPointsComponent>(fabricator.Account))
            return;

        args.Handled = true;

        var delayMultiplier = 1f;
        if (TryComp(args.PowerLoader, out MovementRelayTargetComponent? relay))
            delayMultiplier = _skills.GetSkillDelayMultiplier(relay.Source, ent.Comp.RecycleSkill);

        var delay = ent.Comp.Delay * delayMultiplier;
        var ev = new DropshipFabricatoreRecycleDoafterEvent();
        var doAfter = new DoAfterArgs(EntityManager, args.PowerLoader, delay, ev, args.Target, args.Target, args.Used)
        {
            BreakOnMove = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
            DistanceThreshold = 2.5f,
            RootEntity = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter) && TryComp<PowerLoaderComponent>(args.PowerLoader, out var loader))
            loader.DoAfter = ev.DoAfter;
    }

    private bool CanAttachPopup(
        ref Entity<PowerLoaderComponent?> user,
        Entity<DropshipWeaponPointComponent> target,
        EntityUid used,
        [NotNullWhen(true)] out ContainerSlot? slot)
    {
        slot = null;
        if (!Resolve(user, ref user.Comp, false))
            return false;

        string slotId;
        string msg;
        if (HasComp<DropshipWeaponComponent>(used))
        {
            slotId = target.Comp.WeaponContainerSlotId;
            msg = Loc.GetString("rmc-power-loader-occupied-weapon");
        }
        else if (HasComp<DropshipAmmoComponent>(used))
        {
            if (_transform.GetGrid(target.Owner) is { } grid &&
                _dropship.IsInFlight(grid))
            {
                return false;
            }

            slotId = target.Comp.AmmoContainerSlotId;
            msg = Loc.GetString("rmc-power-loader-occupied-ammo");

            if (!_container.TryGetContainer(target, target.Comp.WeaponContainerSlotId, out var weaponContainer) ||
                weaponContainer.ContainedEntities.Count == 0)
            {
                msg = Loc.GetString("rmc-power-loader-ammo-no-weapon");
                foreach (var buckled in GetBuckled(user))
                {
                    _popup.PopupClient(msg, target, buckled, PopupType.SmallCaution);
                }

                return false;
            }
        }
        else if (HasComp<RMCEquipmentDeployerComponent>(used))
        {
            slotId = target.Comp.WeaponContainerSlotId;
            msg = Loc.GetString("rmc-power-loader-occupied-deployer");
        }
        else
        {
            return false;
        }

        slot = _container.EnsureContainer<ContainerSlot>(target, slotId);
        if (slot.ContainedEntity == null)
            return true;

        foreach (var buckled in GetBuckled(user))
        {
            _popup.PopupClient(msg, target, buckled, PopupType.SmallCaution);
        }

        slot = null;
        return false;
    }

    private bool CanAttachPopup(ref Entity<PowerLoaderComponent?> user,
        EntityUid target,
        string container,
        EntityUid used,
        [NotNullWhen(true)] out ContainerSlot? slot)
    {
        slot = null;
        if (!Resolve(user, ref user.Comp, false))
            return false;

        string slotId;
        string msg;
        if (HasComp<DropshipUtilityComponent>(used) ||
            HasComp<DropshipEngineComponent>(used) ||
            HasComp<DropshipElectronicSystemComponent>(used))
        {
            slotId = container;
            msg = Loc.GetString("rmc-power-loader-occupied");
        }
        else if (HasComp<RMCOrbitalDeployableComponent>(used))
        {
            slotId = container;
            msg = Loc.GetString("rmc-power-loader-occupied-deployable");
        }
        else
        {
            return false;
        }

        slot = _container.EnsureContainer<ContainerSlot>(target, slotId);
        if (slot.ContainedEntity == null)
            return true;

        foreach (var buckled in GetBuckled(user))
        {
            _popup.PopupClient(msg, target, buckled, PopupType.SmallCaution);
        }

        slot = null;
        return false;
    }

    private bool CanAttachPopup(ref Entity<PowerLoaderComponent?> user,
        Entity<DropshipUtilityPointComponent> target,
        EntityUid used,
        [NotNullWhen(true)] out ContainerSlot? slot)
    {
        slot = null;
        var slotId = target.Comp.UtilitySlotId;
        if (HasComp<RMCOrbitalDeployableComponent>(used))
        {
            if (!_container.TryGetContainer(target, target.Comp.UtilitySlotId, out var utilityContainer))
                return false;

            var hasDeployer = false;
            foreach (var containedEntity in utilityContainer.ContainedEntities)
            {
                if (HasComp<RMCOrbitalDeployerComponent>(containedEntity))
                    hasDeployer = true;
            }

            if (!hasDeployer)
                return false;

            slotId = target.Comp.DeployableContainerSlotId;
        }

        return CanAttachPopup(ref user, target, slotId, used, out slot);
    }

    private bool CanDetachPopup(
    ref Entity<PowerLoaderComponent?> user,
    EntityUid target,
    string containerId,
    bool doPopup,
    [NotNullWhen(true)] out ContainerSlot? slot)
    {
        slot = null;
        if (!Resolve(user, ref user.Comp, false))
        {
            return false;
        }

        if (!HasFreeHands(user))
        {
            if (doPopup)
            {
                var msg = Loc.GetString("rmc-power-loader-cant-grab-full", ("mech", user.Owner));
                foreach (var buckled in GetBuckled(user))
                {
                    _popup.PopupClient(msg, target, buckled, PopupType.SmallCaution);
                }
            }

            return false;
        }

        if (_container.TryGetContainer(target, containerId, out var utilityContainer) &&
            utilityContainer.ContainedEntities.Count > 0)
        {
            slot = (ContainerSlot) utilityContainer;
        }

        if (slot == null)
        {
            if (doPopup)
            {
                foreach (var buckled in GetBuckled(user))
                {
                    var msg = Loc.GetString("rmc-power-loader-nothing-attached");
                    _popup.PopupClient(msg, user, buckled, PopupType.SmallCaution);
                }
            }

            return false;
        }

        return true;
    }

    private bool HasFreeHands(Entity<PowerLoaderComponent?> user)
    {
        return _hands.CountFreeHands(user.Owner) > 0;
    }

    internal bool TryGetActivePowerLoader(EntityUid user, [NotNullWhen(true)] out Entity<PowerLoaderComponent>? loader)
    {
        loader = default;

        if (TryComp(user, out PowerLoaderComponent? loaderComp))
        {
            loader = new Entity<PowerLoaderComponent>(user, loaderComp);
            return true;
        }

        if (!HasComp<ActivePowerLoaderPilotComponent>(user) ||
            !TryComp(user, out BuckleComponent? buckle) ||
            buckle.BuckledTo is not { } buckledTo ||
            !TryComp(buckledTo, out PowerLoaderComponent? buckledLoader))
        {
            return false;
        }

        loader = new Entity<PowerLoaderComponent>(buckledTo, buckledLoader);
        return true;
    }

    internal bool TryGetInteractionUser(EntityUid user, out EntityUid actor)
    {
        actor = user;

        if (!TryComp(user, out PowerLoaderComponent? _) ||
            !TryComp(user, out StrapComponent? strap))
        {
            return true;
        }

        foreach (var buckled in strap.BuckledEntities)
        {
            if (HasComp<ActivePowerLoaderPilotComponent>(buckled))
            {
                actor = buckled;
                return true;
            }
        }

        actor = default;
        return false;
    }

    internal bool CanPickupWithActiveHand(EntityUid user)
    {
        if (!TryGetActivePowerLoader(user, out var loader) ||
            !TryGetLoaderHandForUser(user, loader.Value, out var loaderHand))
        {
            return false;
        }

        return !_hands.TryGetHeldItem(loader.Value.Owner, loaderHand, out _);
    }

    internal bool TryPickupWithActiveHand(EntityUid user, EntityUid target)
    {
        if (!TryGetActivePowerLoader(user, out var loader) ||
            !TryGetLoaderHandForUser(user, loader.Value, out var loaderHand) ||
            _hands.TryGetHeldItem(loader.Value.Owner, loaderHand, out _))
        {
            return false;
        }

        _hands.DoPickup(loader.Value, loaderHand, target);
        SyncHands(loader.Value);
        return true;
    }

    private bool CanPickupPopup(
        Entity<PowerLoaderComponent> loader,
        Entity<PowerLoaderGrabbableComponent?> grabbable,
        out TimeSpan delay)
    {
        delay = TimeSpan.Zero;
        if (!Resolve(grabbable, ref grabbable.Comp, false))
            return false;

        if (!HasFreeHands((loader, loader)))
        {
            var msg = Loc.GetString("rmc-power-loader-cant-grab-full", ("mech", loader));
            foreach (var buckled in GetBuckled(loader))
            {
                _popup.PopupClient(msg, buckled, buckled, PopupType.SmallCaution);
            }
        }

        delay = grabbable.Comp.Delay;
        return true;
    }

    private IEnumerable<EntityUid> GetBuckled(EntityUid loader)
    {
        if (!TryComp(loader, out StrapComponent? strap))
            yield break;

        foreach (var entity in strap.BuckledEntities)
        {
            yield return entity;
        }
    }

    private bool TryGetLoaderHandForUser(
        EntityUid user,
        Entity<PowerLoaderComponent> loader,
        [NotNullWhen(true)] out string? loaderHandId)
    {
        loaderHandId = null;

        if (_hands.GetActiveHand(user) is not { } activeHandId ||
            !_hands.TryGetHand(user, activeHandId, out var activeHand))
        {
            return false;
        }

        if (!_hands.EnumerateHands(loader.Owner).TryFirstOrDefault(
                handId =>
                    _hands.TryGetHand(loader.Owner, handId, out var loaderHand) &&
                    loaderHand.Value.Location == activeHand.Value.Location,
                out var matchedHand))
        {
            return false;
        }

        loaderHandId = matchedHand;
        return true;
    }

    private void SyncHands(Entity<PowerLoaderComponent> loader)
    {
        if (_net.IsClient)
            return;

        var virtualContainer = _container.EnsureContainer<Container>(loader, loader.Comp.VirtualContainerId);
        foreach (var buckled in GetBuckled(loader))
        {
            foreach (var hand in _hands.EnumerateHeld(buckled).ToArray())
            {
                Del(hand);
            }

            foreach (var virt in virtualContainer.ContainedEntities.ToArray())
            {
                _virtualItem.DeleteInHandsMatching(buckled, virt);
                _container.Remove(virt, virtualContainer);

                if (_net.IsServer || IsClientSide(virt))
                    Del(virt);
            }
        }

        var toSpawn = new List<(EntityUid? Grabbed, EntProtoId Virtual, string? Name, HandLocation Location)>();
        foreach (var handId in _hands.EnumerateHands(loader.Owner))
        {
            if (!_hands.TryGetHand(loader.Owner, handId, out var hand))
                continue;

            if (!_hands.TryGetHeldItem(loader.Owner, handId, out var held))
            {
                var virtualSide = hand.Value.Location == HandLocation.Right
                    ? loader.Comp.VirtualRight
                    : loader.Comp.VirtualLeft;

                toSpawn.Add((null, virtualSide, null, hand.Value.Location));
                continue;
            }

            var id = DefaultHandVisual;
            if (_powerLoaderGrabbableQuery.TryComp(held, out var grabbable))
                id = hand.Value.Location == HandLocation.Right ? grabbable.VirtualRight : grabbable.VirtualLeft;

            var name = Name(held.Value);
            toSpawn.Add((held, id, name, hand.Value.Location));
        }

        foreach (var (grabbed, spawnVirtual, name, location) in toSpawn)
        {
            if (!TrySpawnInContainer(spawnVirtual, loader, loader.Comp.VirtualContainerId, out var virtualEnt))
                continue;

            var loaderVirtual = EnsureComp<PowerLoaderVirtualItemComponent>(virtualEnt.Value);
            loaderVirtual.Grabbed = grabbed;
            Dirty(virtualEnt.Value, loaderVirtual);

            if (name != null)
                _metaData.SetEntityName(virtualEnt.Value, name);

            foreach (var buckled in GetBuckled(loader))
            {
                if (_hands.EnumerateHands(buckled).TryFirstOrDefault(h => _hands.TryGetHand(buckled, h, out var h2) && h2.Value.Location == location, out var hand) &&
                    _virtualItem.TrySpawnVirtualItemInHand(virtualEnt.Value, buckled, out var virt, empty: hand))
                {
                    EnsureComp<UnremoveableComponent>(virt.Value);
                }
            }
        }
    }

    public void TrySyncHands(Entity<PowerLoaderComponent?> loader)
    {
        if (Resolve(loader, ref loader.Comp, false))
            SyncHands((loader, loader.Comp));
    }

    private void DeleteVirtuals(Entity<PowerLoaderComponent> loader, EntityUid user)
    {
        var virtualContainer = _container.EnsureContainer<Container>(loader, loader.Comp.VirtualContainerId);
        foreach (var contained in virtualContainer.ContainedEntities)
        {
            _virtualItem.DeleteInHandsMatching(user, contained);
        }
    }

    private void RemoveLoader(Entity<PowerLoaderComponent> loader)
    {
        foreach (var buckled in GetBuckled(loader))
        {
            if (TerminatingOrDeleted(buckled))
                continue;

            DeleteVirtuals(loader, buckled);
        }
    }

    private void PickUp(Entity<PowerLoaderComponent> loader, EntityUid target)
    {
        var pickupAttempt = new GettingPickedUpAttemptEvent(loader, target);
        RaiseLocalEvent(target, pickupAttempt);
        if (pickupAttempt.Cancelled)
            return;

        if (!CanPickupPopup(loader, target, out _))
            return;

        foreach (var buckled in GetBuckled(loader))
        {
            if (_hands.GetActiveHand(buckled) is not { } activeId ||
                !_hands.TryGetHand(buckled, activeId, out var active))
            {
                continue;
            }

            if (_hands.EnumerateHands(loader.Owner).TryFirstOrDefault(h => _hands.TryGetHand(loader.Owner, h, out var h2) && h2.Value.Location == active.Value.Location, out var loaderHand))
            {
                _hands.DoPickup(loader, loaderHand, target);
                SyncHands(loader);
                return;
            }
        }
    }
    public void SyncAppearance(Entity<DropshipWeaponPointComponent?> point)
    {
        if (!Resolve(point, ref point.Comp, logMissing: false))
            return;

        if (!_container.TryGetContainer(point, point.Comp.WeaponContainerSlotId, out var weaponContainer) ||
            weaponContainer.ContainedEntities.Count == 0)
        {
            _appearance.SetData(point, DropshipWeaponVisuals.Sprite, "");
            _appearance.SetData(point, DropshipWeaponVisuals.State, "");
            return;
        }

        var hasRounds = false;
        var maxRounds = 0;
        var rounds = 0;
        string? ammoType = null;
        if (_container.TryGetContainer(point, point.Comp.AmmoContainerSlotId, out var ammoContainer))
        {
            foreach (var contained in ammoContainer.ContainedEntities)
            {
                if (TryComp(contained, out DropshipAmmoComponent? ammo))
                {
                    rounds = ammo.Rounds;
                    maxRounds = ammo.MaxRounds;
                    ammoType = ammo.AmmoType;
                    // TODO RMC14 partial reloads? or hide it anyways if below the threshold
                    if (ammo.Rounds >= ammo.RoundsPerShot)
                        hasRounds = true;
                }
            }
        }

        foreach (var contained in weaponContainer.ContainedEntities)
        {
            SpriteSpecifier.Rsi? rsi = null;

            if (TryComp(contained, out DropshipWeaponComponent? weapon))
            {
                if (rounds > 0 && hasRounds)
                {

                    rsi = weapon.AmmoAttachedSprite;
                    if (rsi != null)
                    {
                        if (weapon.UseAmmoSpriteState && weapon.AmmoSpriteStates != null && ammoType != null && weapon.AmmoAttachedSprite is { } defaultSprite
                            && weapon.AmmoSpriteStates.TryGetValue(ammoType, out var ammoSprite))
                        {
                            rsi = new SpriteSpecifier.Rsi(defaultSprite.RsiPath, ammoSprite);
                        }
                        else if (weapon.AmmoAttachedSprite != null && rounds != maxRounds)
                        {
                            foreach (var ammoCount in weapon.AmmoSpriteThresholds)
                            {
                                if (ammoCount > rounds)
                                    continue;

                                rsi = new SpriteSpecifier.Rsi(rsi.RsiPath, weapon.AmmoAttachedSprite.RsiState + "_" + ammoCount);
                                break;
                            }
                        }
                    }
                }
                else if (rounds > 0)
                    rsi = weapon.AmmoEmptyAttachedSprite;
                else
                    rsi = weapon.WeaponAttachedSprite;
            }
            else if (TryComp(contained, out DropshipAttachedSpriteComponent? attachedSprite))
                rsi = attachedSprite.WeaponSlotSprite;

            if (rsi == null)
                continue;

            _appearance.SetData(point, DropshipWeaponVisuals.Sprite, rsi.RsiPath.ToString());
            _appearance.SetData(point, DropshipWeaponVisuals.State, rsi.RsiState);
        }
    }

    private void SyncAppearance(EntityUid point, string container)
    {
        if (!_container.TryGetContainer(point, container, out var utilityContainer) ||
            utilityContainer.ContainedEntities.Count == 0)
        {
            _appearance.SetData(point, DropshipUtilityVisuals.Sprite, "");
            _appearance.SetData(point, DropshipUtilityVisuals.State, "");
            return;
        }

        foreach (var contained in utilityContainer.ContainedEntities)
        {
            if (!TryComp(contained, out DropshipAttachedSpriteComponent? utility))
                continue;

            if (utility.Sprite is not { } rsi)
                continue;

            _appearance.SetData(point, DropshipUtilityVisuals.Sprite, rsi.RsiPath.ToString());
            _appearance.SetData(point, DropshipUtilityVisuals.State, rsi.RsiState);
            return;
        }
    }

    private void RemovePilot(Entity<ActivePowerLoaderPilotComponent> active)
    {
        _buckle.Unbuckle(active.Owner, null);
        RemCompDeferred<ActivePowerLoaderPilotComponent>(active);
    }

    private bool TryGetPointContainer(DropshipDoAfterEvent args, out Entity<PowerLoaderComponent> user, out EntityUid container, out EntityUid contained, [NotNullWhen(true)] out BaseContainer? slot)
    {
        user = default;
        container = default;
        contained = default;
        slot = null;
        if (args.Cancelled ||
            args.Handled ||
            args.Target == null)
        {
            return false;
        }

        if (!TryComp(args.User, out PowerLoaderComponent? powerLoaderComp))
            return false;

        args.Handled = true;
        user = new Entity<PowerLoaderComponent>(args.User, powerLoaderComp);
        container = GetEntity(args.Container);
        contained = GetEntity(args.Contained);
        slot = _container.GetContainer(container, args.Slot);
        return true;
    }

    private void InsertPoint(Entity<PowerLoaderComponent> user, EntityUid contained, BaseContainer slot)
    {
        if (slot.ContainedEntities.Count > 0)
            return;

        var ev = new DropShipAttachmentInsertedEvent(contained);
        RaiseLocalEvent(slot.Owner, ref ev);

        _container.Insert(contained, slot);
        SyncHands((user, user.Comp));
    }

    private void StartPointDetach<T>(Entity<T> ent, ContainerSlot container, Entity<PowerLoaderComponent> user, EntityUid target) where T : IComponent?
    {
        if (!TryComp(container.ContainedEntity, out PowerLoaderDetachableComponent? detachableComponent))
            return;

        var delayMultiplier = 1f;
        if (TryComp(user.Owner, out MovementRelayTargetComponent? relay))
            delayMultiplier = _skills.GetSkillDelayMultiplier(relay.Source, detachableComponent.DetachSkill);

        var delay = detachableComponent.DetachDelay * delayMultiplier;
        var contained = container.ContainedEntity.Value;
        var ev = new DropshipDetachDoAfterEvent(GetNetEntity(ent), GetNetEntity(contained), container.ID);
        var doAfter = new DoAfterArgs(EntityManager, user, delay, ev, target, target)
        {
            BreakOnMove = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
            DistanceThreshold = 2.5f,
            RootEntity = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            user.Comp.DoAfter = ev.DoAfter;
    }

    private void TryStartPointDetach<T>(Entity<T> ent, string container, ref ActivateInWorldEvent args) where T : IComponent?
    {
        if (!TryComp(args.User, out PowerLoaderComponent? loader))
            return;

        args.Handled = true;

        var user = new Entity<PowerLoaderComponent?>(args.User, loader);
        var target = args.Target;
        if (!CanDetachPopup(ref user, ent, container, true, out var slot) ||
            slot.ContainedEntity == null)
        {
            return;
        }

        StartPointDetach(ent, slot, (user, loader), target);
    }

    private void DetachPoint(ref DropshipDetachDoAfterEvent args)
    {
        if (!TryGetPointContainer(args, out var user, out _, out var contained, out var slot))
            return;

        if (TryComp(contained, out DropshipUtilityComponent? utilityComp))
            utilityComp.AttachmentPoint = null;

        var ev = new DropShipAttachmentDetachedEvent(contained);
        RaiseLocalEvent(slot.Owner, ref ev);

        _container.Remove(contained, slot);

        PickUp((user, user.Comp), contained);
        SyncHands((user, user.Comp));
    }

    private void TryGetSlot(EntityUid ent, string container, ref GetAttachmentSlotEvent args)
    {
        var user = new Entity<PowerLoaderComponent?>(GetEntity(args.User), null);
        if (!TryGetEntity(args.Used, out var used))
            return;

        ContainerSlot? slot;
        if (args.BeingAttached)
            CanAttachPopup(ref user, ent, container, used.Value, out slot);
        else
            CanDetachPopup(ref user, ent, container, true, out slot);

        if (slot == null)
            return;

        args.SlotId = slot.ID;
    }

    private void OnWeaponPointContainerChanged(Entity<DropshipWeaponPointComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        SyncAppearance(ent.Owner);
    }

    private void OnUtilityPointContainerChanged(Entity<DropshipUtilityPointComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == ent.Comp.UtilitySlotId)
            SyncAppearance(ent, ent.Comp.UtilitySlotId);
    }

    private void OnEnginePointContainerChanged(Entity<DropshipEnginePointComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == ent.Comp.ContainerId)
            SyncAppearance(ent, ent.Comp.ContainerId);
    }

    private void OnElectronicPointContainerChanged(Entity<DropshipElectronicSystemPointComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == ent.Comp.ContainerId)
            SyncAppearance(ent, ent.Comp.ContainerId);
    }

    private void OnPowerLoaderPilotCatchAttempt(Entity<ActivePowerLoaderPilotComponent> pilot, ref CatchAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void PowerLoaderBeforeMelted(Entity<PowerLoaderComponent> loader, ref BeforeMeltedEvent args)
    {
        var held = _hands.EnumerateHeld(loader.Owner).ToList();
        foreach (var item in held)
        {
            _hands.TryDrop(loader.Owner, item);
        }

        if (TryComp(loader, out StrapComponent? strap))
        {
            foreach (var buckled in strap.BuckledEntities.ToArray())
            {
                _buckle.Unbuckle(buckled, null);
            }
        }
    }

    private bool TryDropLoaderHeld(Entity<PowerLoaderComponent?> loader, EntityCoordinates clickLocation, EntityUid item)
    {
        if (!Resolve(loader, ref loader.Comp, false))
            return false;

        if (!_hands.IsHolding(loader.Owner, item))
            return false;

        var source = loader.Owner.ToCoordinates();
        var coords = _transform.GetMoverCoordinates(clickLocation);
        coords = coords.SnapToGrid(EntityManager);
        if (!source.TryDistance(EntityManager, coords, out var distance))
            return false;

        if (distance < 0.5f)
        {
            var msg = Loc.GetString("rmc-power-loader-too-close");
            foreach (var buckled in GetBuckled(loader))
            {
                _popup.PopupClient(msg, loader, buckled, PopupType.SmallCaution);
            }

            return true;
        }

        if (distance > InteractionRange)
        {
            var msg = Loc.GetString("rmc-power-loader-too-far");
            foreach (var buckled in GetBuckled(loader))
            {
                _popup.PopupClient(msg, loader, buckled, PopupType.SmallCaution);
            }

            return true;
        }

        const CollisionGroup group = Impassable | MidImpassable | HighImpassable | InteractImpassable | MobLayer;
        if (_rmcMap.IsTileBlocked(coords, group) ||
            _rmcMap.TileHasStructure(coords))
        {
            var msg = Loc.GetString("rmc-power-loader-cant-drop-occupied", ("drop", item));
            foreach (var buckled in GetBuckled(loader))
            {
                _popup.PopupClient(msg, loader, buckled, PopupType.SmallCaution);
            }

            return true;
        }

        if (_hands.TryDrop(loader.Owner, item, coords, false))
        {
            if (_powerLoaderGrabbableQuery.HasComp(item))
                _transform.AnchorEntity((item, Transform(item)));

            SyncHands((loader, loader.Comp));
        }

        return true;
    }

    public override void Update(float frameTime)
    {
        var pilots = EntityQueryEnumerator<ActivePowerLoaderPilotComponent>();
        while (pilots.MoveNext(out var uid, out var active))
        {
            if (!TryComp(uid, out BuckleComponent? buckle) ||
                !HasComp<PowerLoaderComponent>(buckle.BuckledTo))
            {
                RemovePilot((uid, active));
            }
        }
    }
}

[ByRefEvent]
public record struct DropShipAttachmentInsertedEvent(EntityUid Inserted);

[ByRefEvent]
public record struct DropShipAttachmentDetachedEvent(EntityUid Detached);
