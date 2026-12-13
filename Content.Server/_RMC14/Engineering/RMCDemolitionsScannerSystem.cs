using Content.Server.Paper;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared._RMC14.Engineering;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Explosion.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Engineering;

public sealed class RMCDemolitionsScannerSystem : EntitySystem
{
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly PaperSystem _paper = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly RMCReagentSystem _reagents = default!;
    [Dependency] private readonly SkillsSystem _skills = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;

    private static readonly EntProtoId PaperPrototype = "Paper";

    private readonly List<EntityUid> _scanTargets = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCDemolitionsScannerComponent, AfterInteractEvent>(OnScan);
        SubscribeLocalEvent<RMCDemolitionsScannerComponent, UseInHandEvent>(OnPrint);
    }

    private void OnScan(Entity<RMCDemolitionsScannerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled ||
            !args.CanReach ||
            args.Target is not { } target ||
            TerminatingOrDeleted(target) ||
            !_hands.IsHolding(args.User, ent.Owner))
        {
            return;
        }

        args.Handled = true;
        if (!_skills.HasSkill(args.User, ent.Comp.Skill, ent.Comp.SkillLevel))
        {
            _popup.PopupEntity(Loc.GetString("rmc-demolitions-scanner-untrained"), ent, args.User);
            return;
        }

        _scanTargets.Clear();
        _scanTargets.Add(target);
        var explosive = false;
        var incendiary = false;

        for (var i = 0; i < _scanTargets.Count; i++)
        {
            var candidate = _scanTargets[i];
            explosive |= HasComp<ExplosiveComponent>(candidate);
            incendiary |= HasIncendiarySolution(candidate);

            if (explosive && incendiary)
                break;

            if (!TryComp(candidate, out ContainerManagerComponent? manager))
                continue;

            foreach (var container in manager.Containers.Values)
            {
                foreach (var item in container.ContainedEntities)
                {
                    if (_scanTargets.Count >= ent.Comp.EntityScanLimit)
                        break;
                    _scanTargets.Add(item);
                }

                if (_scanTargets.Count >= ent.Comp.EntityScanLimit)
                    break;
            }
        }

        var key = (explosive, incendiary) switch
        {
            (true, true) => "rmc-demolitions-scanner-both",
            (true, false) => "rmc-demolitions-scanner-explosive",
            (false, true) => "rmc-demolitions-scanner-incendiary",
            _ => "rmc-demolitions-scanner-clear",
        };
        ent.Comp.LastScan = Loc.GetString(key);
        _popup.PopupEntity(ent.Comp.LastScan, target, args.User);
        _audio.PlayPvs(ent.Comp.ScanSound, ent);
    }

    private bool HasIncendiarySolution(EntityUid uid)
    {
        if (!TryComp(uid, out SolutionContainerManagerComponent? manager))
            return false;

        foreach (var (_, solution) in _solutions.EnumerateSolutions((uid, manager)))
        {
            foreach (var quantity in solution.Comp.Solution.Contents)
            {
                if (_reagents.TryIndex(quantity.Reagent, out var reagent) && reagent.Intensity > 0)
                    return true;
            }
        }

        return false;
    }

    private void OnPrint(Entity<RMCDemolitionsScannerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled ||
            !_hands.IsHolding(args.User, ent.Owner) ||
            !_skills.HasSkill(args.User, ent.Comp.Skill, ent.Comp.SkillLevel))
        {
            return;
        }

        args.Handled = true;
        if (ent.Comp.LastScan is not { } report)
        {
            _popup.PopupEntity(Loc.GetString("rmc-demolitions-scanner-no-report"), ent, args.User);
            return;
        }

        var paper = SpawnNextToOrDrop(PaperPrototype, ent);
        if (TryComp(paper, out PaperComponent? comp))
            _paper.SetContent((paper, comp), FormattedMessage.EscapeText(report));

        _hands.TryPickupAnyHand(args.User, paper);
        ent.Comp.LastScan = null;
        _audio.PlayPvs(ent.Comp.ScanSound, ent);
    }
}
