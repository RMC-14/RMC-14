using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Xenonids.Egg;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;

namespace Content.Shared._RMC14.Xenonids.Blood;

public sealed class XenoPlasmaBloodSystem : EntitySystem
{
    [Dependency] private readonly XenoEggPlasmaSystem _eggPlasma = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solution = default!;

    public bool TryDrawPlasmaBlood(Entity<BloodstreamComponent> target, FixedPoint2 amount, [NotNullWhen(true)] out Solution? drawn)
    {
        drawn = null;
        if (!TryComp(target, out XenoPlasmaBloodComponent? plasmaBlood))
            return false;

        drawn = new Solution();
        if (!_solution.ResolveSolution(target.Owner, target.Comp.BloodSolutionName, ref target.Comp.BloodSolution))
            return true;

        var bloodSolution = target.Comp.BloodSolution.Value;
        var removed = bloodSolution.Comp.Solution.SplitSolutionWithOnly(amount, target.Comp.BloodReagent.Id).Volume;
        if (removed <= FixedPoint2.Zero)
            return true;

        _solution.UpdateChemicals(bloodSolution);

        var perShare = removed / (plasmaBlood.PlasmaTypes.Count + 1);
        drawn.AddReagent(target.Comp.BloodReagent, perShare);
        foreach (var plasma in plasmaBlood.PlasmaTypes)
        {
            drawn.AddReagent(_eggPlasma.CreatePlasma(plasma, target), perShare);
        }

        return true;
    }
}
