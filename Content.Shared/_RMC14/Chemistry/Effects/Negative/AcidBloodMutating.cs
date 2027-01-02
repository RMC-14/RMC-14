using System.Linq;
using Content.Shared._RMC14.Botany;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._RMC14.Chemistry.Effects.Negative;

public sealed partial class AcidBloodMutating : RMCChemicalEffect
{
    public override string Abbreviation => "ABM";

    [DataField]
    public bool Royal;

    [DataField]
    public ProtoId<ReagentPrototype> SelfChem = "RMCXenoBlood";

    [DataField]
    public float MutateChance = 0.1f;

    [DataField]
    public float RoyalChemAddThreshold = 5f;

    [DataField]
    public float RoyalChemAddChance = 0.6f;

    [DataField]
    public int MaxChemicals = 10;

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return "Corrodes plants in a hydroponics tray and scrambles the chemicals they produce.";
    }

    protected override void TickHydroTray(Entity<RMCPlantComponent> plant, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        // cm toxins += 3*volume (royal 6), health -= volume (royal 4*volume)
        var plantTray = args.EntityManager.System<SharedRMCPlantTraySystem>();
        var p = (float) args.Quantity;
        if (plant.Comp.Tray is { } trayUid && GetTray(args.EntityManager, plant) is { } tray)
            plantTray.AdjustToxins((trayUid, tray), (Royal ? 6f : 3f) * p);
        plantTray.AdjustHealth((plant.Owner, plant.Comp, null), -(Royal ? 4f : 1f) * p);

        if (!args.EntityManager.TryGetComponent<RMCPlantChemicalsComponent>(plant.Owner, out var chemicals))
            return;

        var random = IoCManager.Resolve<IRobustRandom>();
        var popup = args.EntityManager.System<SharedPopupSystem>();
        var reagents = args.EntityManager.System<RMCReagentSystem>();
        var plantName = Loc.GetString(plant.Comp.DisplayName);
        if (plantName.Length > 0)
            plantName = plantName.Substring(0, 1).ToUpperInvariant() + plantName.Substring(1);

        if (Royal)
        {
            var counter = chemicals.ChemAddCounter + p;
            plantTray.SetChemAddCounter((plant.Owner, chemicals), counter);

            if (counter < RoyalChemAddThreshold || !random.Prob(RoyalChemAddChance))
                return;

            plantTray.SetChemAddCounter((plant.Owner, chemicals), counter - RoyalChemAddThreshold);

            if (chemicals.Chemicals.Count > MaxChemicals || !chemicals.Chemicals.ContainsKey(SelfChem))
                return;

            var prototype = IoCManager.Resolve<IPrototypeManager>();
            var hydro = prototype.EnumeratePrototypes<ReagentPrototype>()
                .Where(r => !r.Abstract && r.ChemClass == ChemClass.Hydro)
                .Select(r => r.ID)
                .ToList();

            if (hydro.Count == 0)
                return;

            var pick = random.Pick(hydro);
            chemicals.Chemicals.TryAdd(pick, new SeedChemQuantity { Min = 1, PotencyDivisor = random.Next(2, 4), Inherent = false });
            plantTray.DirtyChemicals((plant.Owner, chemicals));
            popup.PopupEntity($"{plantName} flashes an eerie green, you smell {reagents.Index(pick).LocalizedName}!", args.TargetEntity);
            return;
        }

        if (!random.Prob(MutateChance))
            return;

        if (chemicals.Chemicals.Count > 1)
        {
            var removed = random.Pick(chemicals.Chemicals.Keys.ToList());
            chemicals.Chemicals.Remove(removed);
            plantTray.DirtyChemicals((plant.Owner, chemicals));
            popup.PopupEntity($"{plantName} sizzles and pops!", args.TargetEntity, PopupType.SmallCaution);
        }

        if (chemicals.Chemicals.Count > 1 || chemicals.Chemicals.ContainsKey(SelfChem))
            return;

        chemicals.Chemicals.TryAdd(SelfChem, new SeedChemQuantity { Min = 1, PotencyDivisor = 2, Inherent = false });
        plantTray.DirtyChemicals((plant.Owner, chemicals));
        var selfName = reagents.Index(SelfChem).LocalizedName;
        popup.PopupEntity($"{plantName}'s sizzling sputters out, you smell {selfName}!", args.TargetEntity);
    }
}
