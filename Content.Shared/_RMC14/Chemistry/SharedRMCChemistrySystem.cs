using System.Linq;
using Content.Shared._RMC14.ARES;
using Content.Shared._RMC14.ARES.Logs;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared._RMC14.Scaling;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Chemistry;

public abstract class SharedRMCChemistrySystem : EntitySystem
{
    [Dependency] private readonly ARESCoreSystem _core = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private readonly ItemSlotsSystem _itemSlots = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly RMCReagentSystem _rmcReagent = default!;
    [Dependency] private readonly ScalingSystem _scaling = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solution = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly IConfigurationManager _configuration = default!;

    private readonly List<Entity<RMCChemicalDispenserComponent>> _dispensers = new();
    private static readonly EntProtoId<ARESLogTypeComponent> LogCat = "ARESTabMedicalLogs";
    private HashSet<string> _reagentWatchlist = RMCCVars.RMCReagentWatchList.DefaultValue.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet();

    public override void Initialize()
    {
        SubscribeLocalEvent<SolutionComponent, ComponentGetState>(OnSolutionGetState);
        SubscribeLocalEvent<SolutionComponent, ComponentHandleState>(OnSolutionHandleState);

        SubscribeLocalEvent<DetailedExaminableSolutionComponent, ExaminedEvent>(OnDetailedSolutionExamined);

        SubscribeLocalEvent<RMCChemicalDispenserComponent, MapInitEvent>(OnDispenserMapInit);

        SubscribeLocalEvent<RMCToggleableSolutionTransferComponent, MapInitEvent>(OnToggleableSolutionTransferMapInit);
        SubscribeLocalEvent<RMCToggleableSolutionTransferComponent, GetVerbsEvent<AlternativeVerb>>(OnToggleableSolutionTransferVerbs);

        SubscribeLocalEvent<RMCSolutionTransferWhitelistComponent, SolutionTransferAttemptEvent>(OnTransferWhitelistAttempt);

        SubscribeLocalEvent<NoMixingReagentsComponent, ExaminedEvent>(OnNoMixingReagentsExamined);
        SubscribeLocalEvent<NoMixingReagentsComponent, SolutionTransferAttemptEvent>(OnNoMixingReagentsTransferAttempt);

        SubscribeLocalEvent<RMCEmptySolutionComponent, GetVerbsEvent<AlternativeVerb>>(OnEmptySolutionGetVerbs);

        SubscribeLocalEvent<RMCConnectedContainerComponent, GetConnectedContainerEvent>(OnConnectedContainerGet);
        SubscribeLocalEvent<RMCConnectedContainerComponent, EntInsertedIntoContainerMessage>(OnConnectedContainerInsert);
        SubscribeLocalEvent<RMCConnectedContainerComponent, EntRemovedFromContainerMessage>(OnConnectedContainerRemove);

        SubscribeLocalEvent<RMCConnectContainerRelayComponent, SolutionContainerChangedEvent>(OnConnectSolutionChanged);

        SubscribeLocalEvent<RMCHypoTransferAmountsComponent, GetVerbsEvent<AlternativeVerb>>(AddTransferVerbs);

        Subs.BuiEvents<RMCChemicalDispenserComponent>(RMCChemicalDispenserUi.Key,
            subs =>
            {
                subs.Event<RMCChemicalDispenserDispenseSettingBuiMsg>(OnChemicalDispenserSettingMsg);
                subs.Event<RMCChemicalDispenserBeakerBuiMsg>(OnChemicalDispenserBeakerSettingMsg);
                subs.Event<RMCChemicalDispenserEjectBeakerBuiMsg>(OnChemicalDispenserEjectBeakerMsg);
                subs.Event<RMCChemicalDispenserDispenseBuiMsg>(OnChemicalDispenserDispenseMsg);
            });

        Subs.CVar(_configuration, RMCCVars.RMCReagentWatchList, OnReagentWatchListChange, false);
    }

    private void OnSolutionGetState(Entity<SolutionComponent> ent, ref ComponentGetState args)
    {
        var s = new Solution(ent.Comp.Solution, _prototypes);
        args.State = new SolutionComponentState(s);
    }

    private void OnSolutionHandleState(Entity<SolutionComponent> ent, ref ComponentHandleState args)
    {
        if (args.Current is not SolutionComponentState s)
            return;

        ent.Comp.Solution = new Solution(s.Solution, _prototypes);
    }

    private void OnDetailedSolutionExamined(Entity<DetailedExaminableSolutionComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(DetailedExaminableSolutionComponent)))
        {
            args.PushText("It contains:");
            if (!_solution.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution) ||
                solution.Volume <= FixedPoint2.Zero)
            {
                args.PushText("Nothing.");
            }
            else
            {
                foreach (var reagent in solution.Contents)
                {
                    var name = reagent.Reagent.Prototype;
                    if (_rmcReagent.TryIndex(reagent.Reagent.Prototype, out var rmcReagentProto))
                        name = rmcReagentProto.LocalizedName;

                    args.PushText($"{reagent.Quantity.Float():F2} units of {name}");
                }

                args.PushText($"Total volume: {solution.Volume} / {solution.MaxVolume}.");
            }

            if (TryComp<RMCToggleableSolutionTransferComponent>(ent.Owner, out var transferComp))
            {
                var directionText = transferComp.Direction switch
                {
                    SolutionTransferDirection.Input => "Transfer mode: Drawing",
                    SolutionTransferDirection.Output => "Transfer mode: Dispensing",
                    _ => string.Empty,
                };

                if (!string.IsNullOrEmpty(directionText))
                    args.PushText(directionText);
            }
        }
    }

    private void OnDispenserMapInit(Entity<RMCChemicalDispenserComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.ContainerSlotId);
    }

    private void OnToggleableSolutionTransferMapInit(Entity<RMCToggleableSolutionTransferComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Direction = SolutionTransferDirection.Input;
        RemCompDeferred<DrainableSolutionComponent>(ent);
        var refillable = EnsureComp<RefillableSolutionComponent>(ent);
        refillable.Solution = ent.Comp.Solution;
        Dirty(ent, refillable);
    }

    private void OnToggleableSolutionTransferVerbs(Entity<RMCToggleableSolutionTransferComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        var dispensing = HasComp<DrainableSolutionComponent>(ent);
        args.Verbs.Add(new AlternativeVerb
        {
            Text = dispensing ? "Enable drawing" : "Enable dispensing",
            Act = () =>
            {
                dispensing = HasComp<DrainableSolutionComponent>(ent);
                if (dispensing)
                {
                    RemCompDeferred<DrainableSolutionComponent>(ent);
                    var refillable = EnsureComp<RefillableSolutionComponent>(ent);
                    refillable.Solution = ent.Comp.Solution;
                    ent.Comp.Direction = SolutionTransferDirection.Input;
                    Dirty(ent, refillable);
                    _popup.PopupClient("Now drawing", ent, user, PopupType.Medium);
                }
                else
                {
                    RemCompDeferred<RefillableSolutionComponent>(ent);
                    var drainable = EnsureComp<DrainableSolutionComponent>(ent);
                    drainable.Solution = ent.Comp.Solution;
                    ent.Comp.Direction = SolutionTransferDirection.Output;
                    Dirty(ent, drainable);
                    _popup.PopupClient("Now dispensing", ent, user, PopupType.Medium);
                }
            },
        });
    }

    private void OnTransferWhitelistAttempt(Entity<RMCSolutionTransferWhitelistComponent> ent, ref SolutionTransferAttemptEvent args)
    {
        if (ent.Owner == args.From)
        {
            if (_entityWhitelist.IsWhitelistFail(ent.Comp.SourceWhitelist, args.To))
                args.Cancel(Loc.GetString(ent.Comp.Popup));
        }
        else
        {
            if (_entityWhitelist.IsWhitelistFail(ent.Comp.TargetWhitelist, args.From))
                args.Cancel(Loc.GetString(ent.Comp.Popup));
        }
    }

    private void OnNoMixingReagentsExamined(Entity<NoMixingReagentsComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(NoMixingReagentsComponent)))
        {
            args.PushMarkup(Loc.GetString("rmc-fuel-examine-cant-mix"));
        }
    }

    private void OnNoMixingReagentsTransferAttempt(Entity<NoMixingReagentsComponent> ent, ref SolutionTransferAttemptEvent args)
    {
        var tankSolution = args.FromSolution.Comp.Solution;
        var targetSolution = args.ToSolution.Comp.Solution;
        if (targetSolution.Contents.Count > 1)
        {
            args.Cancel(Loc.GetString("rmc-fuel-cant-mix"));
            return;
        }

        foreach (var content in targetSolution.Contents)
        {
            if (tankSolution.Volume > FixedPoint2.Zero &&
                !tankSolution.ContainsReagent(content.Reagent))
            {
                args.Cancel(Loc.GetString("rmc-fuel-cant-mix"));
                return;
            }
        }
    }

    private void OnEmptySolutionGetVerbs(Entity<RMCEmptySolutionComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanComplexInteract)
            return;

        if (!_solution.TryGetSolution(ent.Owner, ent.Comp.Solution, out var solutionEnt, out _) ||
            solutionEnt.Value.Comp.Solution.Volume <= FixedPoint2.Zero)
        {
            return;
        }

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("rmc-empty-solution-verb"),
            Act = () =>
            {
                if (_solution.TryGetSolution(ent.Owner, ent.Comp.Solution, out solutionEnt, out _))
                    _solution.RemoveAllSolution(solutionEnt.Value);
            },
            Priority = 1,
        });
    }

    private void OnChemicalDispenserSettingMsg(Entity<RMCChemicalDispenserComponent> ent, ref RMCChemicalDispenserDispenseSettingBuiMsg args)
    {
        if (!ent.Comp.Settings.Contains(args.Amount))
            return;

        ent.Comp.DispenseSetting = args.Amount;
        Dirty(ent);
    }

    private void OnChemicalDispenserBeakerSettingMsg(Entity<RMCChemicalDispenserComponent> ent, ref RMCChemicalDispenserBeakerBuiMsg args)
    {
        if (!_itemSlots.TryGetSlot(ent, ent.Comp.ContainerSlotId, out var slot) ||
            slot.ContainerSlot?.ContainedEntity is not { } contained ||
            !_solution.TryGetMixableSolution(contained, out var solutionEnt, out _) ||
            !ent.Comp.Settings.Contains(args.Amount))
        {
            return;
        }

        _solution.SplitSolution(solutionEnt.Value, args.Amount);
        DispenserUpdated(ent);
    }

    private void OnChemicalDispenserEjectBeakerMsg(Entity<RMCChemicalDispenserComponent> ent, ref RMCChemicalDispenserEjectBeakerBuiMsg args)
    {
        if (!_itemSlots.TryGetSlot(ent, ent.Comp.ContainerSlotId, out var slot))
            return;

        _itemSlots.TryEjectToHands(ent, slot, args.Actor, true);
        Dirty(ent);
    }

    private void OnChemicalDispenserDispenseMsg(Entity<RMCChemicalDispenserComponent> ent, ref RMCChemicalDispenserDispenseBuiMsg args)
    {
        if (!_itemSlots.TryGetSlot(ent, ent.Comp.ContainerSlotId, out var slot) ||
            slot.ContainerSlot?.ContainedEntity is not { } contained ||
            !_solution.TryGetMixableSolution(contained, out var solutionEnt, out _) ||
            !ent.Comp.Reagents.Contains(args.Reagent) ||
            !TryGetStorage(ent.Comp.Network, out var storage))
        {
            return;
        }

        var dispense = ent.Comp.DispenseSetting;
        var available = solutionEnt.Value.Comp.Solution.AvailableVolume;
        if (dispense > available)
            dispense = available;

        if (dispense == FixedPoint2.Zero)
            return;

        var cost = ent.Comp.FreeReagents.Contains(args.Reagent)
            ? FixedPoint2.Zero
            : ent.Comp.CostPerUnit * dispense;
        if (cost > storage.Comp.Energy)
            return;

        ChangeStorageEnergy(storage, storage.Comp.Energy - cost);
        if (_solution.TryAddReagent(solutionEnt.Value, args.Reagent, ent.Comp.DispenseSetting))
        {
            foreach (string watchedReagent in _reagentWatchlist)
            {
                if (string.Equals(args.Reagent, watchedReagent))
                {
                    var name = args.Reagent;
                    if (_rmcReagent.TryIndex(args.Reagent, out var rmcReagentProto))
                        name = rmcReagentProto.LocalizedName;
                    _core.CreateARESLog(ent, LogCat, (string)$"{Name(args.Actor)} dispensed {dispense}u of {name}.");
                }
            }
        }
    }

    private void OnConnectedContainerGet(Entity<RMCConnectedContainerComponent> ent, ref GetConnectedContainerEvent args)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.ContainerId, out var container) || container.ContainedEntities.Count <= 0)
            return;

        args.ContainerEntity = container.ContainedEntities[0];
    }

    private void OnConnectedContainerInsert(Entity<RMCConnectedContainerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (_timing.ApplyingState)
            return;

        if (!_container.TryGetContainer(ent, ent.Comp.ContainerId, out var conContainer) || args.Container != conContainer)
            return;

        var contained = EnsureComp<RMCConnectContainerRelayComponent>(args.Entity);
        contained.ContainerOwner = ent;
        Dirty(args.Entity, contained);

        if (_solution.TryGetMixableSolution(args.Entity, out _, out var solu))
            UpdateConnectedAppearance(ent, solu);
    }

    private void OnConnectedContainerRemove(Entity<RMCConnectedContainerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.ContainerId, out var container) || args.Container != container)
            return;

        RemCompDeferred<RMCConnectContainerRelayComponent>(args.Entity);
        UpdateConnectedAppearance(ent, null);
    }

    private void OnConnectSolutionChanged(Entity<RMCConnectContainerRelayComponent> ent, ref SolutionContainerChangedEvent args)
    {
        if (ent.Comp.ContainerOwner == null)
            return;

        UpdateConnectedAppearance(ent.Comp.ContainerOwner.Value, args.Solution);
    }

    private void UpdateConnectedAppearance(EntityUid container, Solution? solu)
    {
        if (!HasComp<SolutionContainerVisualsComponent>(container))
            return;

        var solution = new Solution();

        if (solu != null)
            solution = solu;

        _appearance.SetData(container, SolutionContainerVisuals.FillFraction, solution.FillFraction);
        _appearance.SetData(container, SolutionContainerVisuals.Color, solution.GetColor(_prototypes));
        _appearance.SetData(container, SolutionContainerVisuals.SolutionName, Name(container));

        if (solution.GetPrimaryReagentId() is { } reagent)
            _appearance.SetData(container, SolutionContainerVisuals.BaseOverride, reagent.ToString());
    }

    // TODO RMC14 obselete this when upstream hypos + injectors merge is merged
    private void AddTransferVerbs(Entity<RMCHypoTransferAmountsComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        if (!TryComp<HyposprayComponent>(ent, out var hypo))
            return;

        var @event = args;

        var priority = 0;
        var user = args.User;
        var amounts = ent.Comp.TransferAmounts;
        foreach (var amount in amounts)
        {
            if (amount < ent.Comp.MinTransferAmount || amount > ent.Comp.MaxTransferAmount)
                continue;

            AlternativeVerb verb = new();
            verb.Text = Loc.GetString("comp-solution-transfer-verb-amount", ("amount", amount));
            verb.Category = VerbCategory.SetTransferAmount;
            verb.Act = () =>
            {
                hypo.TransferAmount = amount;

                _popup.PopupClient(Loc.GetString("comp-solution-transfer-set-amount", ("amount", amount)), ent, user);

                Dirty(ent, hypo);
            };

            // we want to sort by size, not alphabetically by the verb text.
            verb.Priority = priority;
            priority--;

            args.Verbs.Add(verb);
        }
    }

    public bool TryGetStorage(EntProtoId network, out Entity<RMCChemicalStorageComponent> storage)
    {
        var storages = EntityQueryEnumerator<RMCChemicalStorageComponent>();
        while (storages.MoveNext(out var storageId, out var storageComp))
        {
            if (IsClientSide(storageId))
                continue;

            if (storageComp.Network == network)
            {
                storage = (storageId, storageComp);
                return true;
            }
        }

        storage = default;
        return false;
    }

    public void ChangeStorageEnergy(Entity<RMCChemicalStorageComponent> storage, FixedPoint2 energy)
    {
        storage.Comp.Energy = FixedPoint2.Clamp(energy, FixedPoint2.Zero, storage.Comp.MaxEnergy);
        Dirty(storage);

        var dispensers = EntityQueryEnumerator<RMCChemicalDispenserComponent>();
        while (dispensers.MoveNext(out var dispenserId, out var dispenserComp))
        {
            if (dispenserComp.Network != storage.Comp.Network)
                continue;

            dispenserComp.Energy = energy;
            Dirty(dispenserId, dispenserComp);
        }
    }

    protected virtual void DispenserUpdated(Entity<RMCChemicalDispenserComponent> ent)
    {
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        var storages = EntityQueryEnumerator<RMCChemicalStorageComponent>();
        while (storages.MoveNext(out var storageId, out var storage))
        {
            if (time < storage.RechargeAt)
                continue;

            storage.RechargeAt = time + storage.RechargeEvery;
            Dirty(storageId, storage);

            var storageTransform = Transform(storageId);

            _dispensers.Clear();
            var dispensers = EntityQueryEnumerator<RMCChemicalDispenserComponent>();
            while (dispensers.MoveNext(out var dispenserId, out var dispenser))
            {
                var dispenserTransform = Transform(dispenserId);

                if (dispenser.Network == storage.Network && storageTransform.GridUid == dispenserTransform.GridUid)
                    _dispensers.Add((dispenserId, dispenser));
            }

            var baseMax = storage.BaseMax;
            var baseRecharge = storage.BaseRecharge;
            if (storage.PopulationEnergyScaling &&
                _scaling.TryGetScaling(out var scaling) &&
                scaling.Comp.MaxScale > 0)
            {
                var scale = scaling.Comp.MaxScale;
                baseMax *= scale;
                baseRecharge *= scale;
            }

            storage.MaxEnergy = baseMax + storage.MaxPer * _dispensers.Count;
            storage.Recharge = baseRecharge + storage.RechargePer * _dispensers.Count;

            if (!storage.Updated)
            {
                storage.Updated = true;
                storage.Energy = storage.MaxEnergy;
            }
            else
            {
                storage.Energy = FixedPoint2.Min(storage.MaxEnergy, storage.Energy + storage.Recharge);
            }

            foreach (var dispenser in _dispensers)
            {
                dispenser.Comp.Energy = storage.Energy;
                dispenser.Comp.MaxEnergy = storage.MaxEnergy;
                Dirty(dispenser);
            }
        }
    }

    private void OnReagentWatchListChange(string value, in CVarChangeInfo info)
    {
        HashSet<string> newWatchList = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet();

        _reagentWatchlist = newWatchList;
    }
}
