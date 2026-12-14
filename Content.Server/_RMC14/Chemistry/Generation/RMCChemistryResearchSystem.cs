using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking.Events;
using Content.Shared._RMC14.Chemistry.Generation;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Intel;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Robust.Server.GameStates;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Chemistry.Generation;

public sealed class RMCChemistryResearchSystem : SharedRMCChemistryResearchSystem
{
    [Dependency] private readonly IAdminLogManager _adminLog = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly IChatManager _chat = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly DialogSystem _dialog = default!;
    [Dependency] private readonly RMCChemicalGeneratorSystem _generator = default!;
    [Dependency] private readonly IntelSystem _intel = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly PaperSystem _paper = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly RMCReagentSystem _rmcReagent = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private static readonly EntProtoId<RMCChemistryResearchComponent> ResearchProto = "RMCChemistryResearch";
    private static readonly EntProtoId ContractNotesProto = "RMCChemContractNotes";
    private static readonly EntProtoId ReportProto = "RMCChemResearchReport";
    private static readonly EntProtoId UniqueNotesProto = "RMCChemUniqueSynthesisNotes";

    private static readonly TimeSpan ViewerUpdateInterval = TimeSpan.FromSeconds(1);

    private readonly Dictionary<int, ContractStats> _contractStats = new();

    private EntityUid? _viewedResearch;
    private readonly HashSet<ICommonSession> _viewers = new();
    private readonly HashSet<ICommonSession> _newViewers = new();
    private TimeSpan _nextViewerUpdate;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<IntelChemSynthesisPaperComponent, MapInitEvent>(OnSynthesisPaperMapInit);
        SubscribeLocalEvent<RMCChemSynthesisNotesComponent, BeforeActivatableUIOpenEvent>(OnNotesBeforeUIOpen, before: [typeof(PaperSystem)]);
        SubscribeLocalEvent<RMCChemistryResearchViewerComponent, BoundUIOpenedEvent>(OnViewerUIOpened);
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        EnsureResearch();
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _contractStats.Clear();
        _viewedResearch = null;
        _viewers.Clear();
    }

    private void OnViewerUIOpened(Entity<RMCChemistryResearchViewerComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!TryComp(args.Actor, out ActorComponent? actor))
            return;

        var research = EnsureResearch();
        SyncViewedResearch(research);
        if (_viewers.Add(actor.PlayerSession))
            _pvsOverride.AddSessionOverride(research, actor.PlayerSession);
    }

    private void SyncViewedResearch(EntityUid research)
    {
        if (_viewedResearch == research)
            return;

        _viewedResearch = research;
        _viewers.Clear();
    }

    private void UpdateViewers(EntityUid research)
    {
        SyncViewedResearch(research);

        _newViewers.Clear();
        var machines = EntityQueryEnumerator<RMCChemistryResearchViewerComponent, UserInterfaceComponent>();
        while (machines.MoveNext(out _, out var ui))
        {
            foreach (var actors in ui.Actors.Values)
            {
                foreach (var actorUid in actors)
                {
                    if (TryComp(actorUid, out ActorComponent? actor))
                        _newViewers.Add(actor.PlayerSession);
                }
            }
        }

        foreach (var session in _viewers)
        {
            if (!_newViewers.Contains(session))
                _pvsOverride.RemoveSessionOverride(research, session);
        }

        foreach (var session in _newViewers)
        {
            if (!_viewers.Contains(session))
                _pvsOverride.AddSessionOverride(research, session);
        }

        _viewers.Clear();
        _viewers.UnionWith(_newViewers);
    }

    private void OnSynthesisPaperMapInit(Entity<IntelChemSynthesisPaperComponent> ent, ref MapInitEvent args)
    {
        if (!HasComp<PaperComponent>(ent))
            return;

        var reagentId = _generator.GenerateReagent(_random.Next(1, 3));
        if (!_rmcReagent.TryIndex(reagentId, out var reagent) ||
            !_generator.TryGetRecipeReactants(reagentId.Id, out var ingredients))
        {
            return;
        }

        WriteSynthesisNotes(ent, reagentId, ingredients, _generator.GetProperties(reagent), contract: false);
    }

    public override void Update(float frameTime)
    {
        if (!TryGetResearch(out var research))
            return;

        var time = _timing.CurTime;
        if (time >= _nextViewerUpdate)
        {
            _nextViewerUpdate = time + ViewerUpdateInterval;
            UpdateViewers(research.Value);
        }

        if (time < research.Value.Comp.NextReroll)
            return;

        RerollContracts(research.Value);
    }

    public Entity<RMCChemistryResearchComponent> EnsureResearch()
    {
        if (TryGetResearch(out var research))
            return research.Value;

        var id = Spawn(ResearchProto);
        var comp = EnsureComp<RMCChemistryResearchComponent>(id);
        var ent = (Entity<RMCChemistryResearchComponent>) (id, comp);
        RerollContracts(ent);
        SeedStaticPendingChemicals();

        return ent;
    }

    private void SeedStaticPendingChemicals()
    {
        foreach (var reagent in _prototype.EnumeratePrototypes<ReagentPrototype>())
        {
            if (reagent.ChemClass < ChemClass.Special)
                continue;

            if (_generator.IsGenerated(reagent.ID))
                continue;

            _intel.AddPendingChemical(reagent.ID, reagent.LocalizedName);
        }
    }

    public void TryAwardIdentificationCredits(string reagentId, int credits, FixedPoint2 points)
    {
        var research = EnsureResearch();
        if (!research.Comp.IdentifiedIds.Add(reagentId))
            return;

        research.Comp.Credits += credits;
        Dirty(research);

        _intel.AddAnalyzedChemical(points);
        _intel.MarkChemicalAnalyzed(reagentId);
        InvalidateArchivedReports(clearanceChanged: false);
    }

    public bool TryDiscoverDnaDisintegrating(string reagentName)
    {
        var research = EnsureResearch();
        if (research.Comp.DnaDisintegratingDiscovered || !research.Comp.ReachedXAccess)
            return false;

        research.Comp.DnaDisintegratingDiscovered = true;
        research.Comp.Credits += research.Comp.DnaDisintegratingCredits;
        Dirty(research);

        _intel.AddPoints(research.Comp.DnaDisintegratingPoints);
        _chat.SendAdminAlert($"The research department has discovered DNA_Disintegrating in {reagentName} adding {research.Comp.DnaDisintegratingPoints} bonus tech points.");

        // TODO RMC14: calls the weya Goons (Chemical Investigation Squad) ERT here
        return true;
    }

    public bool TrySpendCredits(int cost)
    {
        var research = EnsureResearch();
        if (cost > research.Comp.Credits)
            return false;

        research.Comp.Credits -= cost;
        Dirty(research);
        return true;
    }

    public void AddCredits(int amount)
    {
        var research = EnsureResearch();
        research.Comp.Credits += amount;
        Dirty(research);
    }

    public int SetCredits(int amount)
    {
        var research = EnsureResearch();
        research.Comp.Credits = Math.Max(amount, 0);
        Dirty(research);
        return research.Comp.Credits;
    }

    public int SetClearance(int level)
    {
        var research = EnsureResearch();
        research.Comp.ClearanceLevel = Math.Clamp(level, 1, research.Comp.MaxClearanceLevel);
        Dirty(research);
        InvalidateArchivedReports(clearanceChanged: true);
        return research.Comp.ClearanceLevel;
    }

    public bool TryRaiseClearance(EntityCoordinates? spawnAt = null)
    {
        var research = EnsureResearch();
        if (research.Comp.ClearanceLevel >= research.Comp.MaxClearanceLevel)
            return false;

        var cost = GetClearanceUpgradeCost(research.Comp);
        if (!TrySpendCredits(cost))
            return false;

        research.Comp.ClearanceLevel++;
        Dirty(research);
        InvalidateArchivedReports(clearanceChanged: true);

        var newHighest = research.Comp.ClearanceLevel > research.Comp.HighestClearanceLevel;
        if (newHighest)
            research.Comp.HighestClearanceLevel = research.Comp.ClearanceLevel;

        if (spawnAt != null)
        {
            _popup.PopupCoordinates($"Clearance access increased to level {research.Comp.ClearanceLevel} for {cost} credits.", spawnAt.Value, PopupType.Medium);

            if (newHighest && SpawnUniqueSynthesisNotes(spawnAt.Value, research.Comp.ClearanceLevel) is { } notes)
                _audio.PlayPvs(research.Comp.FaxSound, notes);
        }

        return true;
    }

    public bool HasXAccess()
    {
        return TryGetResearch(out var research) && research.Value.Comp.ReachedXAccess;
    }

    public bool TryRequestXAccess()
    {
        var research = EnsureResearch();
        if (research.Comp.ReachedXAccess)
            return false;

        if (research.Comp.ClearanceLevel < research.Comp.MaxClearanceLevel)
            return false;

        if (!TrySpendCredits(research.Comp.XAccessCost))
            return false;

        research.Comp.ReachedXAccess = true;
        Dirty(research);
        InvalidateArchivedReports(clearanceChanged: true);
        return true;
    }

    public bool IsLocked(string reagentId)
    {
        return TryGetResearch(out var research) && research.Value.Comp.LockedIds.Contains(reagentId);
    }

    public bool IsIdentified(string reagentId)
    {
        return TryGetResearch(out var research) && research.Value.Comp.IdentifiedIds.Contains(reagentId);
    }

    public void LockLineage(string reagentId)
    {
        var research = EnsureResearch();

        if (!_generator.TryGetOriginalId(reagentId, out var parentId))
        {
            research.Comp.LockedIds.Add(reagentId);
        }
        else
        {
            research.Comp.LockedIds.Add(parentId);
            foreach (var sibling in _generator.GetVariantsOf(parentId))
                research.Comp.LockedIds.Add(sibling);
        }

        Dirty(research);
    }

    public void ForceRerollContracts()
    {
        RerollContracts(EnsureResearch());
    }

    public void RerollContracts(Entity<RMCChemistryResearchComponent> research)
    {
        research.Comp.Contracts.Clear();
        _contractStats.Clear();

        for (var i = 0; i < research.Comp.ContractSlotCount; i++)
        {
            try
            {
                var tier = _random.Next(1, 4);
                var stats = _generator.RollStats(tier);
                _contractStats[research.Comp.Contracts.Count] = stats;
                research.Comp.Contracts.Add(new ContractSlot
                {
                    Name = stats.Name,
                    Tier = tier,
                    PropertyHintId = stats.PropertyHintId,
                    IngredientHintId = stats.IngredientHintId,
                    Taken = false,
                });
            }
            catch (Exception e)
            {
                Log.Error($"RerollContracts: slot {i} failed to roll:\n{e}");
            }
        }

        research.Comp.PickedThisCycle = false;
        research.Comp.NextReroll = _timing.CurTime + research.Comp.ContractRerollNotPicked;
        Dirty(research);

        var computers = EntityQueryEnumerator<RMCResearchComputerComponent>();
        while (computers.MoveNext(out var computerId, out _))
        {
            _popup.PopupEntity("Chemical contracts have been updated!", computerId, PopupType.Medium);
            _audio.PlayPvs(research.Comp.NotifySound, computerId);
        }
    }

    public bool TryTakeContract(int slotIndex, EntityCoordinates spawnAt)
    {
        var research = EnsureResearch();
        if (research.Comp.PickedThisCycle)
            return false;

        if (slotIndex < 0 || slotIndex >= research.Comp.Contracts.Count)
            return false;

        var slot = research.Comp.Contracts[slotIndex];
        if (slot.Taken)
            return false;

        ProtoId<ReagentPrototype> reagentId;
        List<(string Id, int Amount, bool Catalyst)> ingredients;
        List<(ChemGeneratorPropertyPrototype Property, int Level)> properties;

        if (slot.ExistingReagentId is { } existingId)
        {
            if (!_rmcReagent.TryIndex(existingId, out var reagent) ||
                !_generator.TryGetRecipeReactants(existingId, out ingredients))
            {
                return false;
            }

            reagentId = existingId;
            properties = _generator.GetProperties(reagent);
        }
        else if (_contractStats.TryGetValue(slotIndex, out var stats))
        {
            (reagentId, ingredients) = _generator.FinalizeContract(stats, slot.Tier);
            properties = stats.Properties;
        }
        else
        {
            return false;
        }

        slot.Taken = true;
        research.Comp.PickedThisCycle = true;
        research.Comp.NextReroll = _timing.CurTime + research.Comp.ContractRerollPicked;

        var notes = Spawn(ContractNotesProto, spawnAt);
        WriteSynthesisNotes(notes, reagentId, ingredients, properties, contract: true);
        _audio.PlayPvs(research.Comp.FaxSound, notes);
        research.Comp.LastPickedContractReagent = reagentId.Id;

        Dirty(research);
        return true;
    }

    public bool AddContractForReagent(ProtoId<ReagentPrototype> reagentId, int tier)
    {
        tier = Math.Clamp(tier, 1, 3);
        var research = EnsureResearch();

        if (!_rmcReagent.TryIndex(reagentId, out var reagent))
            return false;

        var properties = _generator.GetProperties(reagent);
        if (!_generator.TryGetRecipeReactants(reagentId, out var ingredients))
            ingredients = new();

        var propertyHintId = properties.Count > 0 ? _random.Pick(properties).Property.ID : string.Empty;
        var ingredientHintId = ingredients.Count > 0 ? _random.Pick(ingredients).Id : string.Empty;

        var slotIndex = research.Comp.Contracts.FindIndex(c => !c.Taken);
        if (slotIndex == -1)
            slotIndex = 0;

        var slot = new ContractSlot
        {
            Name = reagent.LocalizedName,
            Tier = tier,
            PropertyHintId = propertyHintId,
            IngredientHintId = ingredientHintId,
            Taken = false,
            ExistingReagentId = reagentId,
        };

        if (slotIndex < research.Comp.Contracts.Count)
            research.Comp.Contracts[slotIndex] = slot;
        else
            research.Comp.Contracts.Add(slot);

        _contractStats.Remove(slotIndex);
        Dirty(research);

        var computers = EntityQueryEnumerator<RMCResearchComputerComponent>();
        while (computers.MoveNext(out var computerId, out _))
        {
            _popup.PopupEntity("Chemical contracts have been updated!", computerId, PopupType.Medium);
            _audio.PlayPvs(research.Comp.NotifySound, computerId);
        }

        return true;
    }

    public bool TryReprintContract(EntityCoordinates spawnAt)
    {
        var research = EnsureResearch();
        if (string.IsNullOrEmpty(research.Comp.LastPickedContractReagent))
            return false;

        var reagentId = research.Comp.LastPickedContractReagent;
        if (!_rmcReagent.TryIndex(reagentId, out var reagent) ||
            !_generator.TryGetRecipeReactants(reagentId, out var ingredients))
        {
            return false;
        }

        var properties = _generator.GetProperties(reagent);

        var notes = Spawn(ContractNotesProto, spawnAt);
        WriteSynthesisNotes(notes, reagentId, ingredients, properties, contract: false);
        _audio.PlayPvs(research.Comp.FaxSound, notes);

        return true;
    }

    private static readonly char[] ExperimentPrefixes = ['C', 'Q', 'V', 'W', 'X', 'Y', 'Z'];
    private static readonly char[] ExperimentSuffixes = ['a', 'b', 'c'];

    public EntityUid? SpawnUniqueSynthesisNotes(EntityCoordinates coords, int tier)
    {
        var notes = Spawn(UniqueNotesProto, coords);
        if (TryGenerateUniqueNotes(notes, tier))
            return notes;

        Del(notes);
        return null;
    }

    public override void EnsureNotesGenerated(Entity<RMCChemSynthesisNotesComponent> notes)
    {
        if (!notes.Comp.Unique || notes.Comp.ReagentId != null)
            return;

        TryGenerateUniqueNotes(notes, notes.Comp.Tier ?? EnsureResearch().Comp.ClearanceLevel);
    }

    private void OnNotesBeforeUIOpen(Entity<RMCChemSynthesisNotesComponent> ent, ref BeforeActivatableUIOpenEvent args)
    {
        EnsureNotesGenerated(ent);
    }

    private bool TryGenerateUniqueNotes(EntityUid notes, int tier)
    {
        var reagentId = _generator.GenerateReagent(tier, ChemClass.Rare);
        if (!_rmcReagent.TryIndex(reagentId, out var reagent) ||
            !_generator.TryGetRecipeReactants(reagentId.Id, out var ingredients))
        {
            return false;
        }

        WriteSynthesisNotes(notes, reagentId, ingredients, _generator.GetProperties(reagent), contract: false, fullReport: true);
        return true;
    }

    private void WriteSynthesisNotes(
        EntityUid notes,
        ProtoId<ReagentPrototype> reagentId,
        List<(string Id, int Amount, bool Catalyst)> ingredients,
        List<(ChemGeneratorPropertyPrototype Property, int Level)> properties,
        bool contract,
        bool fullReport = false)
    {
        var name = GetReagentName(reagentId);
        var title = contract ? $"Contract for {name}" : $"Synthesis of {name}";
        _paper.SetContent(notes, FormatSynthesisNotes(reagentId, title, ingredients, properties, fullReport));
        _metaData.SetEntityName(notes, title);

        var comp = EnsureComp<RMCChemSynthesisNotesComponent>(notes);
        comp.ReagentId = reagentId;
        comp.FullReport = fullReport;
        comp.Properties = fullReport
            ? properties.Select(p => new ChemReportProperty { PropertyId = p.Property.ID, Level = p.Level }).ToList()
            : new List<ChemReportProperty>();

        if (_rmcReagent.TryIndex(reagentId, out var reagent))
        {
            comp.Overdose = (int) (reagent.Overdose ?? FixedPoint2.Zero);
            comp.CriticalOverdose = (int) (reagent.CriticalOverdose ?? FixedPoint2.Zero);
        }

        Dirty(notes, comp);
    }

    private string FormatSynthesisNotes(
        ProtoId<ReagentPrototype> reagentId,
        string title,
        List<(string Id, int Amount, bool Catalyst)> ingredients,
        List<(ChemGeneratorPropertyPrototype Property, int Level)> properties,
        bool fullReport)
    {
        var name = GetReagentName(reagentId);
        var experimentId = $"{_random.Pick(ExperimentPrefixes)}{_random.Next(100, 1000)}{_random.Pick(ExperimentSuffixes)}";

        var sb = new StringBuilder();
        RMCChemPaperFormat.AppendHeader(sb, "Official Weston-Yamada Document", "Experiment Notes");
        sb.AppendLine();
        sb.AppendLine($"[bold][head=3][color=#4A90E2]{title}[/color][/head][/bold]");
        sb.AppendLine();

        sb.AppendLine($"During experiment {experimentId} the theorized compound identified as {name} was successfully synthesized using the following formula:");
        sb.AppendLine();

        foreach (var (id, amount, catalyst) in ingredients.Where(i => !i.Catalyst))
            sb.AppendLine($"- {amount} {GetReagentName(id)}");

        var catalysts = ingredients.Where(i => i.Catalyst).ToList();
        if (catalysts.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("While using the following catalysts:");
            sb.AppendLine();
            foreach (var (id, amount, _) in catalysts)
                sb.AppendLine($"- {amount} {GetReagentName(id)}");
        }

        sb.AppendLine();
        if (fullReport && _rmcReagent.TryIndex(reagentId, out var reagent))
        {
            sb.AppendLine("Chemical has following reaction indicators:");
            sb.AppendLine(_generator.GetIndicatorText(reagentId));
            sb.AppendLine();
            sb.AppendLine("The following properties have been discovered during tests:");

            var description = _generator.IsGenerated(reagentId)
                ? string.Join("\n\n", properties.Select(p => $"[bold]{p.Property.ID} Level {p.Level}[/bold] - {p.Property.Description}"))
                : reagent.LocalizedDescription;
            sb.AppendLine($"[font size={RMCChemPaperFormat.PropertiesFontSize}]{description}[/font]");

            sb.AppendLine();
            sb.AppendLine($"Overdoses at: {(int) (reagent.Overdose ?? FixedPoint2.Zero)} units");
            sb.AppendLine($"Critically Overdoses at: {(int) (reagent.CriticalOverdose ?? FixedPoint2.Zero)} units");
        }
        else
        {
            sb.AppendLine("Testing for chemical properties is currently pending.");
        }

        if (RMCChemPaperFormat.IsVolatile(properties))
        {
            sb.AppendLine();
            sb.AppendLine("[bold]WARNING: UNSTABLE REAGENT. MIX CAREFULLY.[/bold]");
        }

        sb.AppendLine();
        RMCChemPaperFormat.AppendFooter(sb, "Weston-Yamada");

        return RMCChemPaperFormat.Wrap(sb);
    }

    private string GetReagentName(string reagentId)
    {
        return _rmcReagent.TryIndex(reagentId, out var reagent) ? reagent.LocalizedName : reagentId;
    }

    public void SaveDocument(string category, EntityUid report, string compound, bool manualScan = false)
    {
        if (CopyDocument(report, null) is not { } archived)
            return;

        var research = EnsureResearch();
        if (!manualScan)
            EnsureComp<RMCArchivedReportComponent>(archived).Revision = research.Comp.ReportRevision;

        if (!research.Comp.Documents.TryGetValue(category, out var list))
            research.Comp.Documents[category] = list = new List<DocumentEntry>();

        list.Add(new DocumentEntry
        {
            Id = research.Comp.NextDocumentId++,
            Report = GetNetEntity(archived),
            Compound = compound,
            Time = _timing.CurTime,
            ManualScan = manualScan,
        });
        Dirty(research);
    }

    public bool PublishDocument(int id)
    {
        if (!TryGetDocument(id, out _, out _))
            return false;

        var research = EnsureResearch();
        if (!research.Comp.PublishedIds.Add(id))
            return false;

        Dirty(research);
        return true;
    }

    public bool UnpublishDocument(int id)
    {
        if (!TryGetDocument(id, out var category, out var entry))
            return false;

        var research = EnsureResearch();
        var removed = false;
        foreach (var other in research.Comp.Documents[category])
        {
            if (other.Compound == entry.Compound)
                removed |= research.Comp.PublishedIds.Remove(other.Id);
        }

        if (removed)
            Dirty(research);

        return removed;
    }

    public bool IsPublished(int id)
    {
        return TryGetResearch(out var research) && research.Value.Comp.PublishedIds.Contains(id);
    }

    public bool TryGetDocument(int id, out string category, [NotNullWhen(true)] out DocumentEntry? entry)
    {
        category = string.Empty;
        entry = null;
        if (!TryGetResearch(out var research))
            return false;

        foreach (var (key, list) in research.Value.Comp.Documents)
        {
            if (list.FirstOrDefault(e => e.Id == id) is not { } found)
                continue;

            category = key;
            entry = found;
            return true;
        }

        return false;
    }

    private bool TryGetArchivedReport(int id, [NotNullWhen(true)] out EntityUid? report)
    {
        report = null;
        if (!TryGetDocument(id, out _, out var entry) ||
            GetEntity(entry.Report) is not { Valid: true } uid)
        {
            return false;
        }

        EnsureReportCurrent(uid);
        report = uid;
        return true;
    }

    private void EnsureReportCurrent(EntityUid report)
    {
        if (!TryComp(report, out RMCArchivedReportComponent? archived) ||
            !TryGetResearch(out var research) ||
            archived.Revision == research.Value.Comp.ReportRevision)
        {
            return;
        }

        _generator.RefreshReport(report);
        archived.Revision = research.Value.Comp.ReportRevision;
    }

    private void InvalidateArchivedReports(bool clearanceChanged)
    {
        if (!TryGetResearch(out var research))
            return;

        research.Value.Comp.ReportRevision++;
        if (!clearanceChanged)
            return;

        var renamed = false;
        foreach (var list in research.Value.Comp.Documents.Values)
        {
            foreach (var entry in list)
            {
                if (entry.ManualScan ||
                    GetEntity(entry.Report) is not { Valid: true } report ||
                    !HasComp<RMCArchivedReportComponent>(report) ||
                    !_generator.TryGetReportName(report, out var name) ||
                    name == entry.Compound)
                {
                    continue;
                }

                entry.Compound = name;
                renamed = true;
            }
        }

        if (renamed)
            Dirty(research.Value);
    }

    public void RequestAnnouncement(EntityUid computer, int id, EntityUid actor)
    {
        if (!TryGetAnnouncementName(computer, id, actor, out var name))
            return;

        var research = EnsureResearch();
        var minutes = (int) research.Comp.AnnounceCooldown.TotalMinutes;
        _dialog.OpenInput(
            computer,
            actor,
            $"Type a message you want to announce to medical staff regarding {name}. Only personnel with medical HUD will see it. There is a {minutes} minute cooldown to announce again.",
            new RMCResearchComputerAnnounceInputEvent(GetNetEntity(actor), id),
            largeInput: true,
            characterLimit: research.Comp.AnnounceCharacterLimit);
    }

    public void AnnounceDocument(EntityUid computer, int id, EntityUid actor, string text)
    {
        text = text.Trim();
        if (text.Length == 0 || !TryGetAnnouncementName(computer, id, actor, out var name))
            return;

        var research = EnsureResearch();
        var wearers = new HashSet<EntityUid>();
        var receivers = EntityQueryEnumerator<RMCChemicalAdvisoryReceiverComponent>();
        while (receivers.MoveNext(out var uid, out var receiver))
        {
            if (TryGetAdvisoryWearer((uid, receiver), out var wearer))
                wearers.Add(wearer);
        }

        var filter = Filter.Empty().AddWhereAttachedEntity(wearers.Contains);

        var message = $"[bold][color={research.Comp.AnnounceColor.ToHex()}]Chemical Advisory: {FormattedMessage.EscapeText(name)}[/color][/bold]\n{FormattedMessage.EscapeText(text)}";
        _chat.ChatMessageToManyFiltered(filter, ChatChannel.Radio, message, message, default, false, true, null);
        _audio.PlayGlobal(research.Comp.AnnounceSound, filter, true);

        _popup.PopupEntity("The terminal transmits a chemical advisory to medical HUDs.", computer, actor);
        _adminLog.Add(LogType.RMCMarineAnnounce, $"{ToPrettyString(actor):player} sent a chemical advisory announcement about {name}: {text}");
        _chat.SendAdminAlert(actor, $"made a chemical announcement. Contents: ({FormattedMessage.EscapeText(text)})");

        research.Comp.NextAnnounceAt = _timing.CurTime + research.Comp.AnnounceCooldown;
        Dirty(research);
    }

    private bool TryGetAdvisoryWearer(Entity<RMCChemicalAdvisoryReceiverComponent> receiver, out EntityUid wearer)
    {
        wearer = default;
        var worn = receiver.Owner;
        if (!_inventory.TryGetContainingSlot(worn, out var slot) ||
            (slot.SlotFlags & receiver.Comp.Slots) == 0 ||
            !_container.TryGetContainingContainer((worn, null), out var slotContainer))
        {
            return false;
        }

        wearer = slotContainer.Owner;
        return true;
    }

    private bool TryGetAnnouncementName(EntityUid computer, int id, EntityUid actor, [NotNullWhen(true)] out string? name)
    {
        name = null;
        if (!IsPublished(id) || !TryGetDocument(id, out _, out var entry))
        {
            _popup.PopupEntity("The document must be published to announce information to medical staff. Ask the Chief Medical Officer to publish it.", computer, actor);
            return false;
        }

        if (_timing.CurTime < EnsureResearch().Comp.NextAnnounceAt)
        {
            _popup.PopupEntity("You can't announce about chemicals that quickly!", computer, actor);
            return false;
        }

        name = GetEntity(entry.Report) is { Valid: true } report &&
               TryComp(report, out RMCChemResearchReportComponent? reportComp) &&
               reportComp.ReagentId is { } reagentId
            ? GetReagentName(reagentId)
            : entry.Compound;
        return true;
    }

    public bool TryPrintDocument(int id, EntityCoordinates spawnAt)
    {
        if (!TryGetArchivedReport(id, out var original) ||
            CopyDocument(original.Value, spawnAt) is not { } copy)
        {
            return false;
        }

        _audio.PlayPvs(EnsureResearch().Comp.FaxSound, copy);
        return true;
    }

    public bool TrySendDocumentContent(EntityUid computer, int id, EntityUid actor)
    {
        if (!TryGetArchivedReport(id, out var report) ||
            !TryComp(report, out PaperComponent? paper))
        {
            return false;
        }

        var msg = new RMCResearchComputerDocumentContentBuiMsg(
            MetaData(report.Value).EntityPrototype?.ID ?? ContractNotesProto.Id,
            paper.Content,
            new List<StampDisplayInfo>(paper.StampedBy),
            paper.Color,
            paper.TextColor,
            paper.Thickness);
        _ui.ServerSendUiMessage(computer, RMCResearchComputerUi.Key, msg, actor);
        return true;
    }

    public bool TrySaveManualScan(EntityUid item, string category)
    {
        if (!HasComp<PaperComponent>(item) || MetaData(item).EntityPrototype == null)
            return false;

        SaveDocument(category, item, Name(item), manualScan: true);
        return true;
    }

    private EntityUid? CopyDocument(EntityUid original, EntityCoordinates? spawnAt)
    {
        if (!TryComp(original, out PaperComponent? paper))
            return null;

        if (TryComp(original, out RMCChemSynthesisNotesComponent? notes))
            EnsureNotesGenerated((original, notes));

        if (notes is { ReagentId: not null })
        {
            var converted = spawnAt is { } reportCoordinates ? Spawn(ReportProto, reportCoordinates) : Spawn(ReportProto);
            _paper.SetContent(converted, paper.Content);
            _paper.CopyStamps((original, paper), converted);
            _metaData.SetEntityName(converted, Name(original));
            SetReportFromNotes(converted, notes);
            return converted;
        }

        var protoId = HasComp<IntelChemSynthesisPaperComponent>(original)
            ? ContractNotesProto.Id
            : MetaData(original).EntityPrototype?.ID ?? ContractNotesProto.Id;

        var copy = spawnAt is { } coordinates ? Spawn(protoId, coordinates) : Spawn(protoId);
        _paper.SetContent(copy, paper.Content);
        _metaData.SetEntityName(copy, Name(original));

        RMCChemResearchReportComponent? report = null;
        TryCopyComponent(original, copy, ref report, out _);

        return copy;
    }
}
