using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._RMC14.Chemistry.Effects.Negative;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Generation;

public readonly record struct RMCReactionIndicatorContext(
    EntityUid Solution,
    EntityUid Container,
    ReactionPrototype? Reaction,
    string? Result,
    FixedPoint2 Created,
    FixedPoint2 Multiplier,
    Solution? Source
);

public sealed partial class RMCReactionIndicatorSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private RMCReagentSystem _rmcReagent = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public bool TryGetContext<T>(ExecuteEntityEffectEvent<T> args, out RMCReactionIndicatorContext context)
        where T : RMCReactionIndicatorEffect<T>
    {
        context = default;
        if (_net.IsClient || args.Args is not EntityEffectReagentArgs reagentArgs)
            return false;

        var solution = reagentArgs.TargetEntity;
        var container = GetContainer(solution);
        if (!HasComp<RMCReactsUnsafelyComponent>(container))
            return false;

        ReactionPrototype? reaction = null;
        if (args.Effect.Reaction is { } reactionId)
            _prototype.TryIndex(reactionId, out reaction);

        var multiplier = reagentArgs.Quantity;
        string? result = null;
        var created = multiplier;
        if (reaction is { Products.Count: > 0 })
        {
            var (product, amount) = reaction.Products.First();
            result = product.Id;
            created = amount * multiplier;
        }

        context = new RMCReactionIndicatorContext(solution, container, reaction, result, created, multiplier, reagentArgs.Source);
        return true;
    }

    public EntityUid GetContainer(EntityUid solution)
    {
        return CompOrNull<ContainedSolutionComponent>(solution)?.Container ?? solution;
    }

    public bool TryGetTileCoordinates(EntityUid uid, [NotNullWhen(true)] out EntityCoordinates? coordinates)
    {
        coordinates = null;
        var mapCoords = _transform.GetMapCoordinates(uid);
        if (!_map.TryFindGridAt(mapCoords, out var gridUid, out _))
            return false;

        coordinates = _map.MapToGrid(gridUid, mapCoords).SnapToGrid(EntityManager);
        return true;
    }

    public Color GetBurnColor(string? reagent, Color fallback)
    {
        if (reagent != null && _rmcReagent.TryIndex(reagent, out var proto))
            return proto.BurnColor;

        return fallback;
    }

    public bool ContainsCorrosive(Solution solution)
    {
        foreach (var quantity in solution.Contents)
        {
            if (_rmcReagent.HasProperty<Corrosive>(quantity.Reagent.Prototype))
                return true;
        }

        return false;
    }

    public static bool HasBatches(ReactionPrototype reaction, Solution solution, int batches)
    {
        foreach (var (reactant, data) in reaction.Reactants)
        {
            var required = data.Catalyst ? data.Amount : data.Amount * batches;
            if (solution.GetTotalPrototypeQuantity(reactant) < required)
                return false;
        }

        return true;
    }
}
