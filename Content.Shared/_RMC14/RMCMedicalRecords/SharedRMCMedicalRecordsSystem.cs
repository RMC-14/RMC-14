using System.Linq;
using Content.Shared._RMC14.Body;
using Content.Shared._RMC14.Body.Organs;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Medical.HUD.Events;
using Content.Shared._RMC14.Medical.Scanner;
using Content.Shared._RMC14.Medical.Surgery.Steps.Parts;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.Body.Systems;
using Content.Shared.Clock;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.RMCMedicalRecords;

/// <summary>
///     Creates <see cref="RMCMedicalRecord"/> entries in the station record set when a general record is created.
///     Also manages entity-bound scan data on <see cref="RMCLastBodyScanResultComponent"/>.
/// </summary>
public abstract partial class SharedRMCMedicalRecordsSystem : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private HealthScannerSystem _healthScanner = default!;
    [Dependency] private RMCOrganSystem _organ = default!;
    [Dependency] private SharedRMCBloodstreamSystem _rmcBloodstream = default!;
    [Dependency] private RMCReagentSystem _rmcReagent = default!;
    [Dependency] private SkillsSystem _skills = default!;
    //[Dependency] private StationRecordsSystem _stationRecords = default!;
    [Dependency] private SharedGameTicker _ticker = default!;

    private static readonly ProtoId<DamageGroupPrototype> BruteGroup = "Brute";
    private static readonly ProtoId<DamageGroupPrototype> BurnGroup = "Burn";
    private static readonly ProtoId<DamageGroupPrototype> ToxinGroup = "Toxin";

    private const int MinimumSkillLvl = 2;
    private static readonly EntProtoId<SkillDefinitionComponent> MedicalSkill = "RMCSkillMedical";

    private readonly List<Entity<RMCOrganComponent>> _organs = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RMCLastBodyScanResultComponent, GetVerbsEvent<ExamineVerb>>(OnMedicalRecordExamineVerb);
    }
/* TODO RMC14 Medical Records Console
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AfterGeneralRecordCreatedEvent>(OnGeneralRecordCreated);
    }

    private void OnGeneralRecordCreated(AfterGeneralRecordCreatedEvent ev)
    {
        _stationRecords.AddRecordEntry(ev.Key, new RMCMedicalRecord());
        _stationRecords.Synchronize(ev.Key);
    }
*/

    private void OnMedicalRecordExamineVerb(Entity<RMCLastBodyScanResultComponent> ent, ref GetVerbsEvent<ExamineVerb> args)
    {
        if (!args.CanInteract)
            return;

        if (!_skills.HasSkill(args.User, MedicalSkill, MinimumSkillLvl))
            return;

        var scanEvent = new HolocardScanEvent(false, SlotFlags.EYES | SlotFlags.HEAD);
        RaiseLocalEvent(args.User, ref scanEvent);
        if (!scanEvent.CanScan)
            return;

        var hasScan = ent.Comp.LastScanTime is not null && ent.Comp.LastScanState is not null;
        var verbMessage = hasScan
            ? Loc.GetString("rmc-records-examine-scan-time", ("time", ent.Comp.LastScanTime!))
            : Loc.GetString("rmc-records-examine-no-scan");

        var target = ent.Owner;
        var verb = new ExamineVerb
        {
            Act = () =>
            {
                if (hasScan)
                    RaiseLocalEvent(new OpenStoredScanEvent(GetNetEntity(target)));
            },
            Text = Loc.GetString("rmc-records-examine-verb-text"),
            Message = verbMessage,
            Category = VerbCategory.Examine,
            Icon = new SpriteSpecifier.Rsi(new("/Textures/_RMC14/Objects/Misc/paper.rsi"), "folder_blue"),
            Disabled = !hasScan,
        };

        args.Verbs.Add(verb);
    }

    /// <summary>
    ///     Attempts to retrieve the entity-bound medical record component.
    /// </summary>
    public bool TryGetMedicalRecord(EntityUid uid, out RMCLastBodyScanResultComponent record)
    {
        return TryComp(uid, out record!);
    }

    public void UpdateMedicalRecordFromScan(EntityUid target, HealthScanDetailLevel detailLevel)
    {
        if (!TryGetMedicalRecord(target, out var medRecord))
            return;

        var worldTime = (EntityQuery<GlobalTimeManagerComponent>().FirstOrDefault()?.TimeOffset ?? TimeSpan.Zero) + _ticker.RoundDuration();
        medRecord.LastScanTime = worldTime.ToString(@"hh\:mm");
        medRecord.LastScanState = _healthScanner.GetScanState(target, detailLevel);
        medRecord.AutodocScanData = GenerateAutodocData(target);
        Dirty(target, medRecord);
    }

    private List<RMCAutodocScanData> GenerateAutodocData(EntityUid target)
    {
        var autodocData = new List<RMCAutodocScanData>();

        if (TryComp<DamageableComponent>(target, out var damageable))
        {
            if (damageable.DamagePerGroup.GetValueOrDefault(BruteGroup) > 0)
                autodocData.Add(new RMCAutodocScanData(RMCAutodocProcedures.Brute, Loc.GetString("rmc-records-autodoc-brute")));

            if (damageable.DamagePerGroup.GetValueOrDefault(BurnGroup) > 0)
                autodocData.Add(new RMCAutodocScanData(RMCAutodocProcedures.Burn, Loc.GetString("rmc-records-autodoc-burn")));

            if (damageable.DamagePerGroup.GetValueOrDefault(ToxinGroup) > 0)
                autodocData.Add(new RMCAutodocScanData(RMCAutodocProcedures.Toxin, Loc.GetString("rmc-records-autodoc-toxin")));
        }

        foreach (var part in _body.GetBodyChildren(target))
        {
            if (HasComp<CMIncisionOpenComponent>(part.Id))
            {
                autodocData.Add(new RMCAutodocScanData(RMCAutodocProcedures.CloseIncisions, Loc.GetString("rmc-records-autodoc-incision")));
                break;
            }
        }

        // TODO RMC14 Remove Shrapnel

        if (_rmcBloodstream.TryGetBloodSolution(target, out var bloodstream) && bloodstream.Volume < bloodstream.MaxVolume)
            autodocData.Add(new RMCAutodocScanData(RMCAutodocProcedures.Blood, Loc.GetString("rmc-records-autodoc-blood")));

        if (_rmcBloodstream.TryGetChemicalSolution(target, out _, out var chemSol))
        {
            foreach (var reagentQuantity in chemSol.Contents)
            {
                if (!_rmcReagent.TryIndex(reagentQuantity.Reagent, out var reagentProto))
                    continue;

                if (reagentProto.Overdose is { } overdose && reagentQuantity.Quantity >= overdose)
                {
                    autodocData.Add(new RMCAutodocScanData(RMCAutodocProcedures.Dialysis, Loc.GetString("rmc-records-autodoc-dialysis")));
                    break;
                }
            }
        }

        // TODO RMC-14 Internal Bleeding, Broken Bones

        _organ.GetOrgans(target, _organs);
        foreach (var organ in _organs)
        {
            if (_organ.CanMend(organ.AsNullable()))
            {
                autodocData.Add(new RMCAutodocScanData(
                    RMCAutodocProcedures.OrganDamage,
                    Loc.GetString("rmc-records-autodoc-organs")));
                break;
            }
        }

        if (_organ.GetEyeSurgeryStep(target) != null)
        {
            autodocData.Add(new RMCAutodocScanData(
                RMCAutodocProcedures.EyeSurgery,
                Loc.GetString("rmc-records-autodoc-eyes")));
        }

        if (TryComp<VictimInfectedComponent>(target, out var infected) && !infected.IsBursting)
            autodocData.Add(new RMCAutodocScanData(RMCAutodocProcedures.Larva, Loc.GetString("rmc-records-autodoc-larva")));

        return autodocData;
    }
}
