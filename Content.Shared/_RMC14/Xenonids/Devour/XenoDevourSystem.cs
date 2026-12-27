using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Attachable.Components;
using Content.Shared._RMC14.CombatMode;
using Content.Shared._RMC14.Fireman;
using Content.Shared._RMC14.Hands;
using Content.Shared._RMC14.Inventory;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Storage;
using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.TrainingDummy;
using Content.Shared._RMC14.Vents;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Logs;
using Content.Shared.Buckle.Components;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.Effects;
using Content.Shared.FixedPoint;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Devour;

public sealed partial class XenoDevourSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private SharedMeleeWeaponSystem _meleeWeapon = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;

    private EntityQuery<DevouredComponent> _devouredQuery;
    private EntityQuery<XenoDevourComponent> _xenoDevourQuery;

    public override void Initialize()
    {
        _devouredQuery = GetEntityQuery<DevouredComponent>();
        _xenoDevourQuery = GetEntityQuery<XenoDevourComponent>();

        SubscribeLocalEvent<ActionBlockIfDevouredComponent, RMCActionUseAttemptEvent>(OnDevouredActionUseAttempt);

        SubscribeLocalEvent<DevourableComponent, CanDropDraggedEvent>(OnDevourableCanDropDragged);
        SubscribeLocalEvent<DevourableComponent, DragDropDraggedEvent>(OnDevourableDragDropDragged);
        SubscribeLocalEvent<DevourableComponent, BeforeRangedInteractEvent>(OnDevourableBeforeRangedInteract);
        SubscribeLocalEvent<DevourableComponent, ShouldHandleVirtualItemInteractEvent>(OnDevourableShouldHandle);

        SubscribeLocalEvent<DevouredComponent, ComponentStartup>(OnDevouredStartup);
        SubscribeLocalEvent<DevouredComponent, ComponentRemove>(OnDevouredRemove);
        SubscribeLocalEvent<DevouredComponent, EntGotRemovedFromContainerMessage>(OnDevouredRemovedFromContainer);
        SubscribeLocalEvent<DevouredComponent, InteractionAttemptEvent>(OnDevouredInteractionAttempt);
        SubscribeLocalEvent<DevouredComponent, UpdateCanMoveEvent>(OnDevouredAttempt);
        SubscribeLocalEvent<DevouredComponent, ThrowAttemptEvent>(OnDevouredAttempt);
        SubscribeLocalEvent<DevouredComponent, DropAttemptEvent>(OnDevouredDropAttempt);
        SubscribeLocalEvent<DevouredComponent, UseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<DevouredComponent, PickupAttemptEvent>(OnDevouredPickupAttempt);
        SubscribeLocalEvent<DevouredComponent, IsEquippingAttemptEvent>(OnDevouredIsEquippingAttempt);
        SubscribeLocalEvent<DevouredComponent, IsUnequippingAttemptEvent>(OnDevouredIsUnequippingAttempt);
        SubscribeLocalEvent<DevouredComponent, RMCCombatModeInteractOverrideUserEvent>(OnDevouredTryAttack);
        SubscribeLocalEvent<DevouredComponent, ShotAttemptedEvent>(OnDevouredShotAttempted);
        SubscribeLocalEvent<DevouredComponent, MoveInputEvent>(OnDevouredMoveInput);

        SubscribeLocalEvent<UsableWhileDevouredComponent, MeleeHitEvent>(UsuableByDevouredMeleeHit);

        SubscribeLocalEvent<XenoDevourComponent, CanDropTargetEvent>(OnXenoCanDropTarget);
        SubscribeLocalEvent<XenoDevourComponent, ActivateInWorldEvent>(OnXenoActivate);
        SubscribeLocalEvent<XenoDevourComponent, DoAfterAttemptEvent<XenoDevourDoAfterEvent>>(OnXenoDevourDoAfterAttempt);
        SubscribeLocalEvent<XenoDevourComponent, XenoDevourDoAfterEvent>(OnXenoDevourDoAfter);
        SubscribeLocalEvent<XenoDevourComponent, XenoRegurgitateActionEvent>(OnXenoRegurgitateAction);
        SubscribeLocalEvent<XenoDevourComponent, EntityTerminatingEvent>(OnXenoTerminating);
        SubscribeLocalEvent<XenoDevourComponent, MobStateChangedEvent>(OnXenoMobStateChanged);
        SubscribeLocalEvent<XenoDevourComponent, RMCCombatModeInteractOverrideUserEvent>(OnXenoCombatModeInteract);
        SubscribeLocalEvent<XenoDevourComponent, InteractUsingEvent>(OnXenoDevouredInteractWith);
        SubscribeLocalEvent<XenoDevourComponent, VentEnterAttemptEvent>(OnXenoDevouredVentAttempt);
        SubscribeLocalEvent<XenoDevourComponent, RMCPullToggleEvent>(OnXenoDevourPullToggle);

        SubscribeLocalEvent<UsableWhileDevouredComponent, CMGetArmorPiercingEvent>(OnUsableWhileDevouredGetArmorPiercing);
    }

    private void OnDevouredActionUseAttempt(Entity<ActionBlockIfDevouredComponent> ent, ref RMCActionUseAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var user = args.User;
        if (HasComp<DevouredComponent>(user))
        {
            args.Cancelled = true;
            _popup.PopupClient(Loc.GetString("comp-climbable-cant-interact"), user, user, PopupType.SmallCaution);
        }
    }

    private void OnDevourableShouldHandle(Entity<DevourableComponent> ent, ref ShouldHandleVirtualItemInteractEvent args)
    {
        if (HasComp<XenoDevourComponent>(args.Event.User) &&
            args.Event.User == args.Event.Target)
        {
            args.Handle = true;
        }
    }

    private void OnDevourableCanDropDragged(Entity<DevourableComponent> devourable, ref CanDropDraggedEvent args)
    {
        if (HasComp<XenoDevourComponent>(args.User))
        {
            args.CanDrop = true;
            args.Handled = true;
        }
    }

    private void OnDevourableDragDropDragged(Entity<DevourableComponent> devourable, ref DragDropDraggedEvent args)
    {
        if (args.User != args.Target)
            return;

        if (StartDevour(args.User, devourable))
            args.Handled = true;
    }

    private void OnDevourableBeforeRangedInteract(Entity<DevourableComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.User != args.Target)
            return;

        if (StartDevourPulled(args.User))
            args.Handled = true;
    }

    private void OnDevouredStartup(Entity<DevouredComponent> devoured, ref ComponentStartup args)
    {
        _blocker.UpdateCanMove(devoured);
    }

    private void OnDevouredRemove(Entity<DevouredComponent> devoured, ref ComponentRemove args)
    {
        _blocker.UpdateCanMove(devoured);

        if (_timing.ApplyingState)
            return;

        if (_container.TryGetContainingContainer((devoured, null), out var container) &&
            TryComp(container.Owner, out XenoDevourComponent? devour) &&
            container.ID != devour.DevourContainerId)
        {
            _container.Remove(devoured.Owner, container);
        }
    }

    private void OnDevouredRemovedFromContainer(Entity<DevouredComponent> devoured, ref EntGotRemovedFromContainerMessage args)
    {
        if (!_timing.ApplyingState)
            RemCompDeferred<DevouredComponent>(devoured);
    }
    private void OnDevouredInteractionAttempt(Entity<DevouredComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target == null)
            return;

        if ((!HasComp<UsableWhileDevouredComponent>(args.Target) && (!HasComp<StorageComponent>(args.Target) || HasComp<StorageOpenDoAfterComponent>(args.Target)))
            && (!_container.TryGetContainingContainer(ent.Owner, out var container) ||
            !HasComp<XenoDevourComponent>(container.Owner) || args.Target != container.Owner))
        {
            args.Cancelled = true;
            return;
        }

    }

    private void OnXenoDevouredInteractWith(Entity<XenoDevourComponent> ent, ref InteractUsingEvent args)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.DevourContainerId, out var container))
            return;

        if (!container.Contains(args.User) || !TryComp<DevouredComponent>(args.User, out var devoured))
            return;

        args.Handled = true;
        DevouredHandleBreakout((args.User, devoured));
    }

    private void OnDevouredDropAttempt(Entity<DevouredComponent> devoured, ref DropAttemptEvent args)
    {
        if (_hands.TryGetActiveItem(devoured.Owner, out var heldItem) && !HasComp<UsableWhileDevouredComponent>(heldItem))
            args.Cancel();
    }

    private void OnDevouredAttempt<T>(Entity<DevouredComponent> devoured, ref T args) where T : CancellableEntityEventArgs
    {
        args.Cancel();
    }

    private void OnUseAttempt(Entity<DevouredComponent> ent, ref UseAttemptEvent args)
    {
        if (!HasComp<UsableWhileDevouredComponent>(args.Used))
            args.Cancel();
    }

    private void OnDevouredPickupAttempt(Entity<DevouredComponent> ent, ref PickupAttemptEvent args)
    {
        if (!HasComp<UsableWhileDevouredComponent>(args.Item))
            args.Cancel();
    }

    private void OnDevouredIsEquippingAttempt(Entity<DevouredComponent> devoured, ref IsEquippingAttemptEvent args)
    {
        if (!HasComp<UsableWhileDevouredComponent>(args.Equipment))
            args.Cancel();
    }

    private void OnDevouredIsUnequippingAttempt(Entity<DevouredComponent> devoured, ref IsUnequippingAttemptEvent args)
    {
        if (TryComp<UsableWhileDevouredComponent>(args.Equipment, out var usableDevoured) && usableDevoured.CanUnequip)
            return;

        args.Cancel();
    }

    private void OnDevouredShotAttempted(Entity<DevouredComponent> devoured, ref ShotAttemptedEvent args)
    {
        if (!HasComp<GunUsableWhileDevouredComponent>(args.Used))
            args.Cancel();
    }

    private void OnDevouredMoveInput(Entity<DevouredComponent> devoured, ref MoveInputEvent args)
    {
        if (!args.HasDirectionalMovement)
            return;

        DevouredHandleBreakout(devoured);
    }

    private void OnDevouredTryAttack(Entity<DevouredComponent> devoured, ref RMCCombatModeInteractOverrideUserEvent args)
    {
        args.Handled = true;
        args.CanInteract = true;
    }

    private void UsuableByDevouredMeleeHit(Entity<UsableWhileDevouredComponent> weapon, ref MeleeHitEvent args)
    {
        if (!TryComp<DevouredComponent>(args.User, out var devoured))
            return;

        args.Handled = true;
        DevouredHandleBreakout((args.User, devoured));
    }

    private void UpdateHeldStruggle(Entity<DevouredComponent> devoured)
    {
        if (!TryComp(devoured, out InputMoverComponent? input) || !input.HasDirectionalMovement)
            return;

        DevouredHandleBreakout(devoured);
    }

    private void DevouredHandleBreakout(Entity<DevouredComponent> devoured)
    {
        var time = _timing.CurTime;
        var nextAttackAt = devoured.Comp.NextDevouredAttackTimeAllowed;
        if (_timing.ApplyingState || time < nextAttackAt)
            return;

        if (HasComp<StunnedComponent>(devoured) || !_mobState.IsAlive(devoured))
            return;

        var weapon = _hands.GetActiveItem(devoured.Owner);

        if (weapon == null || !TryComp<UsableWhileDevouredComponent>(weapon, out var usuable) ||
            !TryComp<MeleeWeaponComponent>(weapon, out var melee))
            return;

        //Sanity Check
        if (!_container.TryGetContainingContainer((devoured, null), out var container) ||
                !TryComp(container.Owner, out XenoDevourComponent? devour) ||
                container.ID != devour.DevourContainerId)
        {
            return;
        }

        devoured.Comp.NextDevouredAttackTimeAllowed = time + devoured.Comp.TimeBetweenStruggles;
        Dirty(devoured);

        //Reset attack cooldown so we don't like, go crazy
        melee.NextAttack = devoured.Comp.NextDevouredAttackTimeAllowed;
        DirtyField(weapon.Value, melee, nameof(MeleeWeaponComponent.NextAttack));

        if (!_timing.IsFirstTimePredicted)
            return;

        if (_net.IsClient)
        {
            if (devoured.Comp.LastPredictedHitAt is { } lastHit &&
                nextAttackAt <= lastHit &&
                time - lastHit < devoured.Comp.TimeBetweenStruggles)
            {
                return;
            }

            devoured.Comp.LastPredictedHitAt = time;
        }

        var totalDamage = new DamageSpecifier(_meleeWeapon.GetDamage(weapon.Value, devoured));
        if (TryComp<BonusMeleeDamageComponent>(weapon.Value, out var bonusDamageComp))
        {
            if (bonusDamageComp.BonusDamage != null)
                totalDamage += bonusDamageComp.BonusDamage;
        }

        var weaponTransform = Transform(weapon.Value);
        var children = weaponTransform.ChildEnumerator;
        while (children.MoveNext(out var childUid))
        {
            if (!TryComp<AttachableWeaponMeleeModsComponent>(childUid, out var modsComp))
                continue;
            foreach (var set in modsComp.Modifiers)
            {
                if (set.BonusDamage != null)
                    totalDamage += set.BonusDamage;
            }
        }

        totalDamage *= usuable.DamageMult;

        var damage = _damage.TryChangeDamage(container.Owner, totalDamage, true, false, origin: devoured, tool: weapon);

        _audio.PlayPredicted(melee.HitSound, container.Owner.ToCoordinates(), devoured);

        if (!(damage?.GetTotal() > FixedPoint2.Zero))
            return;

        var filter = Filter.Pvs(container.Owner, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == devoured.Owner);
        _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { container.Owner }, filter);

        //Logging
        _adminLogger.Add(LogType.MeleeHit,
                    LogImpact.Medium,
                    $"{ToPrettyString(devoured):actor} attacked while devoured by {ToPrettyString(container.Owner):subject} with {weapon} and dealt {damage.GetTotal():damage} damage");

        //TODO RMC14 Gib chance on very low health based on remaining health, maybe. It was removed but it's part of cap rework sooooo
        //shrug
    }

    private void OnXenoCanDropTarget(Entity<XenoDevourComponent> xeno, ref CanDropTargetEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<DevourableComponent>(args.Dragged) && xeno.Owner == args.User)
        {
            args.CanDrop = true;
            args.Handled = true;
        }
    }

    private void OnXenoActivate(Entity<XenoDevourComponent> xeno, ref ActivateInWorldEvent args)
    {
        if (args.User != args.Target)
            return;

        if (StartDevourPulled(args.User))
            args.Handled = true;
    }

    private void OnXenoDevourPullToggle(Entity<XenoDevourComponent> xeno, ref RMCPullToggleEvent args)
    {
        if (StartDevourPulled(xeno))
            args.Handled = true;
    }

    private void OnXenoDevourDoAfterAttempt(Entity<XenoDevourComponent> ent, ref DoAfterAttemptEvent<XenoDevourDoAfterEvent> args)
    {
        if (args.DoAfter.Args.Target is not { } target ||
            !CanDevour(ent, target, out _, true))
        {
            args.Cancel();
        }
    }

    private void OnXenoDevourDoAfter(Entity<XenoDevourComponent> xeno, ref XenoDevourDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        if (!CanDevour(xeno, target, out _, true))
            return;

        args.Handled = true;

        var attemptEv = new XenoTargetDevouredAttemptEvent();
        RaiseLocalEvent(target, ref attemptEv);

        if (attemptEv.Cancelled)
            return;

        var targetName = Identity.Name(target, EntityManager, xeno);
        var container = _container.EnsureContainer<ContainerSlot>(xeno, xeno.Comp.DevourContainerId);
        if (!_container.Insert(target, container))
        {
            _popup.PopupClient(Loc.GetString("cm-xeno-devour-failed", ("target", targetName)), xeno, xeno, PopupType.SmallCaution);
            return;
        }

        var devoured = EnsureComp<DevouredComponent>(target);
        devoured.WarnAt = _timing.CurTime + xeno.Comp.WarnAfter;
        devoured.RegurgitateAt = _timing.CurTime + xeno.Comp.RegurgitateAfter;
        devoured.NextDevouredAttackTimeAllowed = TimeSpan.Zero;

        var selfMessage = Loc.GetString("cm-xeno-devour-self", ("target", targetName));
        _popup.PopupClient(selfMessage, xeno, xeno, PopupType.Medium);

        var others = Filter.PvsExcept(xeno).Recipients;
        foreach (var other in others)
        {
            if (other.AttachedEntity is not { } otherEnt)
                continue;

            if (otherEnt == target)
            {
                var targetMessage = Loc.GetString("cm-xeno-devour-target", ("user", Identity.Name(xeno, EntityManager, target)));
                _popup.PopupEntity(targetMessage, xeno, otherEnt);
            }
            else
            {
                var otherXeno = ("user", Identity.Name(xeno, EntityManager, otherEnt));
                var otherTarget = ("target", Identity.Name(target, EntityManager, otherEnt));
                var otherMessage = Loc.GetString("cm-xeno-devour-observer", otherXeno, otherTarget);
                _popup.PopupEntity(otherMessage, xeno, otherEnt, PopupType.MediumCaution);
            }
        }

        var ev = new XenoDevouredEvent(target, xeno.Owner);
        RaiseLocalEvent(target, ref ev, true);
    }

    private void OnXenoRegurgitateAction(Entity<XenoDevourComponent> xeno, ref XenoRegurgitateActionEvent args)
    {
        if (!_container.TryGetContainer(xeno, xeno.Comp.DevourContainerId, out var container) ||
            container.ContainedEntities.Count == 0)
        {
            _popup.PopupClient(Loc.GetString("cm-xeno-none-devoured"), xeno, xeno);
            return;
        }

        args.Handled = true;
        var ents = _container.EmptyContainer(container);
        _popup.PopupClient(Loc.GetString("cm-xeno-devour-hurl-out"), xeno, xeno, PopupType.MediumCaution);
        _audio.PlayPredicted(xeno.Comp.RegurgitateSound, xeno, xeno);
        foreach (var ent in ents)
        {
            var ev = new RegurgitateEvent(GetNetEntity(xeno.Owner), GetNetEntity(ent));
            RaiseLocalEvent(xeno, ev);

            _stun.TryStun(ent, xeno.Comp.RegurgitationStun, true);
        }
    }

    private void OnXenoTerminating(Entity<XenoDevourComponent> xeno, ref EntityTerminatingEvent args)
    {
        if (_timing.ApplyingState)
            return;

        RegurgitateAll(xeno);
    }

    private void OnXenoMobStateChanged(Entity<XenoDevourComponent> xeno, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        RegurgitateAll(xeno);
    }

    private void OnXenoCombatModeInteract(Entity<XenoDevourComponent> ent, ref RMCCombatModeInteractOverrideUserEvent args)
    {
        if (ent.Owner != args.Target)
            return;

        if (CompOrNull<PullerComponent>(ent)?.Pulling is not { } pulling)
            return;

        if (!HasComp<DevourableComponent>(pulling))
            return;

        args.Handled = true;
    }

    private void OnXenoDevouredVentAttempt(Entity<XenoDevourComponent> ent, ref VentEnterAttemptEvent args)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.DevourContainerId, out var container))
            return;

        foreach (var devouredEnt in container.ContainedEntities)
        {
            if (HasComp<InfectStopOnDeathComponent>(devouredEnt))
                continue;

            _popup.PopupClient(Loc.GetString("rmc-vent-crawling-devoured"), ent, ent, PopupType.SmallCaution);

            args.Cancel();
            return;
        }
    }

    private void OnUsableWhileDevouredGetArmorPiercing(Entity<UsableWhileDevouredComponent> ent, ref CMGetArmorPiercingEvent args)
    {
        if (IsHeldByDevoured(ent))
            args.Piercing += 100;
    }

    private bool IsHeldByDevoured(EntityUid item)
    {
        return _container.TryGetContainingContainer((item, null), out var marine) &&
               _devouredQuery.HasComp(marine.Owner) &&
               _hands.IsHolding(marine.Owner, item) &&
               _container.TryGetContainingContainer((marine.Owner, null), out var xeno) &&
               _xenoDevourQuery.TryComp(xeno.Owner, out var devour) &&
               xeno.ID == devour.DevourContainerId;
    }

    private bool CanDevour(EntityUid xeno, EntityUid victim, [NotNullWhen(true)] out XenoDevourComponent? devour, bool popup = false)
    {
        var targetName = Identity.Name(victim, EntityManager, xeno);
        devour = default;
        if (xeno == victim ||
            !TryComp(xeno, out devour) ||
            HasComp<DevouredComponent>(victim) ||
            !HasComp<DevourableComponent>(victim))
        {
            return false;
        }

        if (_mobState.IsIncapacitated(xeno) ||
            HasComp<XenoNestedComponent>(victim))
        {
            if (popup)
                _popup.PopupClient(Loc.GetString("cm-xeno-devour-failed-cant-now"), victim, xeno);

            return false;
        }

        if (HasComp<SynthComponent>(victim) || HasComp<RMCTrainingDummyComponent>(victim))
        {
            if (popup)
                _popup.PopupClient(Loc.GetString("cm-xeno-devour-fake-host"), victim, xeno);

            return false;
        }

        if (HasComp<XenoComponent>(victim))
        {
            if (popup)
                _popup.PopupClient(Loc.GetString("cm-xeno-devour-success"), victim, xeno);

            return false;
        }

        if (_mobState.IsDead(victim))
        {
            if (popup)
            {
                _popup.PopupClient(Loc.GetString("cm-xeno-devour-failed-target-roting", ("target", targetName)), victim, xeno);
            }

            return false;
        }

        if (_container.TryGetContainer(xeno, devour.DevourContainerId, out var container) &&
            container.ContainedEntities.Count > 0)
        {
            devour = null;

            if (popup)
                _popup.PopupClient(Loc.GetString("cm-xeno-devour-failed-stomach-full"), victim, xeno, PopupType.SmallCaution);

            return false;
        }

        if (TryComp(victim, out BuckleComponent? buckle) && buckle.BuckledTo is { } strap)
        {
            if (popup)
            {
                _popup.PopupClient(Loc.GetString("cm-xeno-devour-failed-target-buckled", ("strap", strap), ("target", targetName)), victim, xeno);
            }
        }

        if (!_rmcPulling.IsPulling(xeno, victim))
        {
            if (popup)
            {
                _popup.PopupClient(Loc.GetString("cm-xeno-devour-failed-target-not-grabbed", ("target", targetName)), victim, xeno);
            }
            return false;
        }

        return true;
    }

    private bool StartDevour(EntityUid xeno, EntityUid target)
    {
        if (!CanDevour(xeno, target, out var devour, true))
            return false;

        var doAfter = new DoAfterArgs(EntityManager, xeno, devour.DevourDelay, new XenoDevourDoAfterEvent(), xeno, target)
        {
            BreakOnMove = true,
            AttemptFrequency = AttemptFrequency.EveryTick,
            ForceVisible = true,
        };

        var selfMessage = Loc.GetString("cm-xeno-devour-start-self", ("target", Identity.Name(target, EntityManager, xeno)));
        _popup.PopupClient(selfMessage, target, xeno);

        var others = Filter.PvsExcept(xeno).Recipients;
        foreach (var other in others)
        {
            if (other.AttachedEntity is not { } otherEnt)
                continue;

            if (otherEnt == target)
            {
                var targetMessage = Loc.GetString("cm-xeno-devour-start-target", ("user", Identity.Name(xeno, EntityManager, target)));
                _popup.PopupEntity(targetMessage, xeno, otherEnt, PopupType.MediumCaution);
            }
            else
            {
                var otherXeno = ("user", Identity.Name(xeno, EntityManager, otherEnt));
                var otherTarget = ("target", Identity.Name(target, EntityManager, otherEnt));
                var otherMessage = Loc.GetString("cm-xeno-devour-start-observer", otherXeno, otherTarget);
                _popup.PopupEntity(otherMessage, target, otherEnt, PopupType.SmallCaution);
            }
        }

        _doAfter.TryStartDoAfter(doAfter);
        return true;
    }

    private bool StartDevourPulled(EntityUid xeno)
    {
        if (CompOrNull<PullerComponent>(xeno)?.Pulling is not { } pulling)
            return false;

        return StartDevour(xeno, pulling);
    }

    private bool Regurgitate(Entity<DevouredComponent> devoured, Entity<XenoDevourComponent?> xeno, bool doFeedback = true)
    {
        if (!Resolve(xeno, ref xeno.Comp))
            return true;

        if (!_container.TryGetContainer(xeno, xeno.Comp.DevourContainerId, out var container) ||
            !_container.Remove(devoured.Owner, container))
        {
            return true;
        }

        var ev = new RegurgitateEvent(GetNetEntity(xeno.Owner), GetNetEntity(devoured.Owner));
        RaiseLocalEvent(xeno, ev);

        if (doFeedback)
            DoFeedback((xeno, xeno.Comp));

        return false;
    }

    private void RegurgitateAll(Entity<XenoDevourComponent> xeno)
    {
        if (!_container.TryGetContainer(xeno, xeno.Comp.DevourContainerId, out var container))
            return;

        var any = false;
        foreach (var contained in container.ContainedEntities)
        {
            if (TryComp(contained, out DevouredComponent? devoured) &&
                Regurgitate((contained, devoured), (xeno, xeno), false))
            {
                any = true;
            }
        }

        if (any)
            DoFeedback(xeno);
    }

    private void DoFeedback(Entity<XenoDevourComponent> xeno)
    {
        if (_net.IsServer)
        {
            _popup.PopupEntity(Loc.GetString("cm-xeno-devour-hurl-out"), xeno, xeno, PopupType.MediumCaution);
            _audio.PlayPvs(xeno.Comp.RegurgitateSound, xeno);
        }
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
        {
            if (_player.LocalEntity is not { } player || !_devouredQuery.TryComp(player, out var localDevoured) || IsPaused(player))
                return;

            var previousTickTime = _timing.CurTime - _timing.TickPeriod;
            if (previousTickTime < localDevoured.RegurgitateAt)
                UpdateHeldStruggle((player, localDevoured));

            return;
        }

        var time = _timing.CurTime;
        var devoured = EntityQueryEnumerator<DevouredComponent, TransformComponent>();
        while (devoured.MoveNext(out var uid, out var comp, out var xform))
        {
            UpdateHeldStruggle((uid, comp));

            if (!_container.TryGetContainingContainer((uid, xform), out var container) ||
                !TryComp(container.Owner, out XenoDevourComponent? devour) ||
                container.ID != devour.DevourContainerId)
            {
                RemCompDeferred<DevouredComponent>(uid);
                continue;
            }

            var xeno = container.Owner;
            if (_mobState.IsDead(uid))
            {
                Regurgitate((uid, comp), (xeno, devour));
                continue;
            }

            if (!comp.Warned && time >= comp.WarnAt)
            {
                comp.Warned = true;
                _popup.PopupEntity(Loc.GetString("cm-xeno-devour-regurgitate", ("target", Identity.Name(uid, EntityManager, xeno))), xeno, xeno, PopupType.MediumCaution);
            }

            if (time >= comp.RegurgitateAt)
            {
                if (Regurgitate((uid, comp), (xeno, devour)))
                    _popup.PopupEntity(Loc.GetString("cm-xeno-devour-hurl-out"), xeno, xeno, PopupType.MediumCaution);
            }
        }
    }
}

[ByRefEvent]
public record struct XenoTargetDevouredAttemptEvent(bool Cancelled = false);

/// <summary>
/// Event that is raised whenever a mob is devoured by another mob
/// </summary>
/// <param name="Target">The Entity who was devoured</param>
/// <param name="User">The Entity who caused the devouring</param>
[ByRefEvent]
public record struct XenoDevouredEvent(EntityUid Target, EntityUid User);
