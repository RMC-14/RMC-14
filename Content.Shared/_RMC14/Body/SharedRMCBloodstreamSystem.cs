using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Body;

public abstract partial class SharedRMCBloodstreamSystem : EntitySystem
{
    [Dependency] private SharedBloodstreamSystem _bloodstream = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private RMCReagentSystem _rmcReagent = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;

    private readonly List<ReagentId> _reagentsToRemove = new();

    public virtual bool TryGetBloodSolution(EntityUid uid, [NotNullWhen(true)] out Solution? solution)
    {
        // TODO RMC14
        return _solution.TryGetSolution(uid, "bloodstream", out _, out solution);
    }

    public virtual bool TryGetChemicalSolution(EntityUid uid, out Entity<SolutionComponent> solutionEnt, [NotNullWhen(true)] out Solution? solution)
    {
        // TODO RMC14
        solutionEnt = default;
        if (!_solution.TryGetSolution(uid, "chemicals", out var nullableSolutionEnt, out solution))
            return false;

        solutionEnt = nullableSolutionEnt.Value;
        return true;
    }

    public virtual bool IsBleeding(EntityUid uid)
    {
        // TODO RMC14
        return false;
    }

    public void RemoveBloodstreamToxins(EntityUid body, FixedPoint2 amount)
    {
        if (!TryGetChemicalSolution(body, out var solutionEnt, out _))
            return;

        _reagentsToRemove.Clear();
        foreach (var content in solutionEnt.Comp.Solution.Contents)
        {
            if (!_rmcReagent.TryIndex(content.Reagent, out var reagent))
                continue;

            if (!reagent.Toxin)
                continue;

            _reagentsToRemove.Add(content.Reagent);
        }

        foreach (var remove in _reagentsToRemove)
        {
            _solution.RemoveReagent(solutionEnt, remove, amount);
        }
    }

    public void RemoveBloodstreamChemical(EntityUid body, ProtoId<ReagentPrototype> reagentId, FixedPoint2 amount)
    {
        if (!TryGetChemicalSolution(body, out var solutionEnt, out _))
            return;

        _solution.RemoveReagent(solutionEnt, reagentId, amount);
    }

    public bool RemoveBloodstreamAlcohols(EntityUid body, FixedPoint2 amount)
    {
        if (!TryGetChemicalSolution(body, out var solutionEnt, out _))
            return false;

        _reagentsToRemove.Clear();
        foreach (var content in solutionEnt.Comp.Solution.Contents)
        {
            if (!_rmcReagent.TryIndex(content.Reagent, out var reagent))
                continue;

            if (!reagent.Alcohol)
                continue;

            _reagentsToRemove.Add(content.Reagent);
        }

        var alcoholRemoved = _reagentsToRemove.Count > 0;

        foreach (var remove in _reagentsToRemove)
        {
            _solution.RemoveReagent(solutionEnt, remove, amount);
        }

        return alcoholRemoved;
    }

    // cm13 BLOOD_NUTRITION_COST - entities without hunger (synths) regenerate for free
    public bool TryPayBloodRegenHunger(Entity<BloodstreamComponent> ent)
    {
        if (ent.Comp.BloodRegenHungerCost <= 0f || !TryComp(ent, out HungerComponent? hunger))
            return true;

        var cost = ent.Comp.BloodRegenHungerCost * (float) ent.Comp.BloodRefreshAmount;
        if (_hunger.GetHunger(hunger) < cost)
            return false;

        _hunger.ModifyHunger(ent, -cost, hunger);
        return true;
    }

    public bool TryModifyBloodLevelQuiet(Entity<BloodstreamComponent?> ent, FixedPoint2 amount)
    {
        if (!Resolve(ent, ref ent.Comp, logMissing: false)
            || !_solution.ResolveSolution(ent.Owner, ent.Comp.BloodSolutionName, ref ent.Comp.BloodSolution))
            return false;

        if (amount >= 0)
            return _solution.TryAddReagent(ent.Comp.BloodSolution.Value, ent.Comp.BloodReagent, amount, null, _bloodstream.GetEntityBloodData(ent));

        _solution.SplitSolution(ent.Comp.BloodSolution.Value, -amount);
        return true;
    }
}
