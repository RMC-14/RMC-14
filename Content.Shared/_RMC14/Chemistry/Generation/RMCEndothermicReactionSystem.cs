using System.Diagnostics.CodeAnalysis;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCEndothermicReactionSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private RMCReactionIndicatorSystem _indicator = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<MobStateComponent>> _nearby = new();
    private readonly List<Entity<RMCEndothermicReactionComponent, SolutionComponent>> _toTick = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<SolutionComponent, ReactionAttemptEvent>(OnReactionAttempt);
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        _toTick.Clear();
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<RMCEndothermicReactionComponent, SolutionComponent>();
        while (query.MoveNext(out var uid, out var endothermic, out var solution))
        {
            if (time >= endothermic.NextTick)
                _toTick.Add((uid, endothermic, solution));
        }

        foreach (var ent in _toTick)
        {
            if (TerminatingOrDeleted(ent))
                continue;

            Tick(ent);
        }
    }

    private void OnReactionAttempt(Entity<SolutionComponent> ent, ref ReactionAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (TryGetEffect(args.Reaction, out var effect))
        {
            args.Cancelled = true;
            if (_net.IsClient || HasComp<RMCEndothermicReactionComponent>(ent))
                return;

            if (!RMCReactionIndicatorSystem.HasBatches(args.Reaction, ent.Comp.Solution, effect.Batches))
                return;

            var endothermic = AddComp<RMCEndothermicReactionComponent>(ent);
            endothermic.Reaction = args.Reaction.ID;
            endothermic.NextTick = _timing.CurTime + effect.Delay;
            Dirty(ent, endothermic);
            return;
        }

        if (TryComp<RMCEndothermicReactionComponent>(ent, out var running) && running.Active)
            args.Cancelled = true;
    }

    private void Tick(Entity<RMCEndothermicReactionComponent, SolutionComponent> ent)
    {
        var solutionEnt = new Entity<SolutionComponent>(ent, ent.Comp2);
        if (!_prototype.TryIndex(ent.Comp1.Reaction, out var reaction) ||
            !TryGetEffect(reaction, out var effect) ||
            !RMCReactionIndicatorSystem.HasBatches(reaction, ent.Comp2.Solution, effect.Batches))
        {
            RemComp<RMCEndothermicReactionComponent>(ent);
            _solution.UpdateChemicals(solutionEnt);
            return;
        }

        var container = _indicator.GetContainer(ent);
        if (_random.Prob(effect.BubblesChance))
        {
            _popup.PopupEntity("The solution bubbles.", container, PopupType.Small);
            _audio.PlayPvs(effect.BubblesSound, container);
        }

        var solution = ent.Comp2.Solution;
        foreach (var (reactant, data) in reaction.Reactants)
        {
            if (!data.Catalyst)
                solution.RemoveReagent(reactant, data.Amount * effect.Batches, ignoreReagentData: true);
        }

        foreach (var (product, amount) in reaction.Products)
        {
            solution.AddReagent(product, amount * effect.Batches);
        }

        _nearby.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(container), effect.ColdRange, _nearby);
        foreach (var mob in _nearby)
        {
            if (_random.Prob(effect.ColdChance))
                _popup.PopupEntity($"{Name(container)} feels extremely cold to touch.", mob, mob);
        }

        ent.Comp1.Active = true;
        ent.Comp1.NextTick = _timing.CurTime + effect.Interval;
        Dirty(ent, ent.Comp1);

        _solution.UpdateChemicals(solutionEnt);
    }

    private static bool TryGetEffect(ReactionPrototype reaction, [NotNullWhen(true)] out RMCEndothermicReactionEffect? effect)
    {
        foreach (var reactionEffect in reaction.Effects)
        {
            if (reactionEffect is RMCEndothermicReactionEffect found)
            {
                effect = found;
                return true;
            }
        }

        effect = null;
        return false;
    }
}
