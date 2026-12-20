using Content.Server.Body.Components;
using Content.Shared._RMC14.Chemistry.Effects;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared._RMC14.Medical.Stasis;
using Content.Shared.Administration.Logs;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Database;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Collections;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Body.Systems
{
    /// <inheritdoc/>
    public sealed partial class MetabolizerSystem : SharedMetabolizerSystem
    {
        [Dependency] private IGameTiming _gameTiming = default!;
        [Dependency] private IPrototypeManager _prototypeManager = default!;
        [Dependency] private IRobustRandom _random = default!;
        [Dependency] private ISharedAdminLogManager _adminLogger = default!;
        [Dependency] private MobStateSystem _mobStateSystem = default!;
        [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;

        // RMC14
        [Dependency] private CMStasisBagSystem _cmStasisBag = default!;

        private readonly List<ReagentQuantity> _metabolizing = new();

        private EntityQuery<OrganComponent> _organQuery;
        private EntityQuery<SolutionContainerManagerComponent> _solutionQuery;

        public override void Initialize()
        {
            base.Initialize();

            _organQuery = GetEntityQuery<OrganComponent>();
            _solutionQuery = GetEntityQuery<SolutionContainerManagerComponent>();

            SubscribeLocalEvent<MetabolizerComponent, ComponentInit>(OnMetabolizerInit);
            SubscribeLocalEvent<MetabolizerComponent, MapInitEvent>(OnMapInit);
            SubscribeLocalEvent<MetabolizerComponent, EntityUnpausedEvent>(OnUnpaused);
            SubscribeLocalEvent<MetabolizerComponent, ApplyMetabolicMultiplierEvent>(OnApplyMetabolicMultiplier);
        }

        private void OnMapInit(Entity<MetabolizerComponent> ent, ref MapInitEvent args)
        {
            ent.Comp.NextUpdate = _gameTiming.CurTime + ent.Comp.AdjustedUpdateInterval;
        }

        private void OnUnpaused(Entity<MetabolizerComponent> ent, ref EntityUnpausedEvent args)
        {
            ent.Comp.NextUpdate += args.PausedTime;
        }

        private void OnMetabolizerInit(Entity<MetabolizerComponent> entity, ref ComponentInit args)
        {
            if (!entity.Comp.SolutionOnBody)
            {
                _solutionContainerSystem.EnsureSolution(entity.Owner, entity.Comp.SolutionName, out _);
            }
            else if (_organQuery.CompOrNull(entity)?.Body is { } body)
            {
                _solutionContainerSystem.EnsureSolution(body, entity.Comp.SolutionName, out _);
            }
        }

        private void OnApplyMetabolicMultiplier(Entity<MetabolizerComponent> ent, ref ApplyMetabolicMultiplierEvent args)
        {
            ent.Comp.UpdateIntervalMultiplier = args.Multiplier;
        }

        public override void Update(float frameTime)
        {
            base.Update(frameTime);

            var metabolizers = new ValueList<(EntityUid Uid, MetabolizerComponent Component)>(Count<MetabolizerComponent>());
            var query = EntityQueryEnumerator<MetabolizerComponent>();

            while (query.MoveNext(out var uid, out var comp))
            {
                metabolizers.Add((uid, comp));
            }

            foreach (var (uid, metab) in metabolizers)
            {
                // Only update as frequently as it should
                if (_gameTiming.CurTime < metab.NextUpdate)
                    continue;

                metab.NextUpdate += metab.AdjustedUpdateInterval;
                TryMetabolize((uid, metab));
            }
        }

        private void TryMetabolize(Entity<MetabolizerComponent, OrganComponent?, SolutionContainerManagerComponent?> ent)
        {
            _organQuery.Resolve(ent, ref ent.Comp2, logMissing: false);
            if (!_cmStasisBag.CanOrganMetabolize((ent, ent.Comp2)))
                return;

            // First step is get the solution we actually care about
            var solutionName = ent.Comp1.SolutionName;
            Solution? solution = null;
            Entity<SolutionComponent>? soln = default!;
            EntityUid? solutionEntityUid = null;

            if (ent.Comp1.SolutionOnBody)
            {
                if (ent.Comp2?.Body is { } body)
                {
                    if (!_solutionQuery.Resolve(body, ref ent.Comp3, logMissing: false))
                        return;

                    _solutionContainerSystem.TryGetSolution((body, ent.Comp3), solutionName, out soln, out solution);
                    solutionEntityUid = body;
                }
            }
            else
            {
                if (!_solutionQuery.Resolve(ent, ref ent.Comp3, logMissing: false))
                    return;

                _solutionContainerSystem.TryGetSolution((ent, ent), solutionName, out soln, out solution);
                solutionEntityUid = ent;
            }

            if (solutionEntityUid is null
                || soln is null
                || solution is null
                || solution.Contents.Count == 0)
            {
                return;
            }

            // randomize the reagent list so we don't have any weird quirks
            // like alphabetical order or insertion order mattering for processing
            // var list = solution.Contents.ToArray(); // RMC14 the code below is not re-entry safe
            _metabolizing.Clear();
            _metabolizing.AddRange(solution.Contents);
            _random.Shuffle(_metabolizing);

            int reagents = 0;

            // RMC14 dead mobs dont metabolize
            // TODO RMC14 cm13 also processes every reagent inactive cryo cell with 1u cryoxadone or clonexadone
            var deadEntity = ent.Comp2?.Body ?? solutionEntityUid.Value;
            var isDead = TryComp<MobStateComponent>(deadEntity, out var deadState) && _mobStateSystem.IsDead(deadEntity, deadState);

            foreach (var (reagent, quantity) in _metabolizing)
            {
                if (!_prototypeManager.TryIndexReagent<ReagentPrototype>(reagent.Prototype, out var proto))
                    continue;

                var mostToRemove = FixedPoint2.Zero;
                if (proto.Metabolisms is null)
                {
                    if (ent.Comp1.RemoveEmpty && !isDead) // RMC14
                    {
                        solution.RemoveReagent(reagent, FixedPoint2.New(1));
                    }

                    continue;
                }

                // we're done here entirely if this is true
                if (reagents >= ent.Comp1.MaxReagentsProcessable)
                    return;


                // loop over all our groups and see which ones apply
                if (ent.Comp1.MetabolismGroups is null)
                    continue;

                foreach (var group in ent.Comp1.MetabolismGroups)
                {
                    if (!proto.Metabolisms.TryGetValue(group.Id, out var entry))
                        continue;

                    // RMC14
                    var rateMultiplier = 1f;
                    foreach (var groupEffect in entry.Effects)
                    {
                        if (groupEffect is RMCChemicalEffect rmcGroupEffect)
                            rateMultiplier *= rmcGroupEffect.MetabolismRateMultiplier;
                    }

                    var rate = entry.MetabolismRate * group.MetabolismRateModifier * rateMultiplier; // RMC14

                    // Remove $rate, as long as there's enough reagent there to actually remove that much
                    mostToRemove = FixedPoint2.Clamp(rate, 0, quantity);

                    float scale = (float) mostToRemove / (float) rate;

                    // if it's possible for them to be dead, and they are,
                    // then we shouldn't process any effects, but should probably
                    // still remove reagents
                    // RMC14 dead mobs keep their reagents
                    // if (TryComp<MobStateComponent>(solutionEntityUid.Value, out var state))
                    // {
                    //     if (!proto.WorksOnTheDead && _mobStateSystem.IsDead(solutionEntityUid.Value, state))
                    //         continue;
                    // }
                    if (isDead && !proto.WorksOnTheDead)
                    {
                        mostToRemove = FixedPoint2.Zero;
                        continue;
                    }
                    // RMC14

                    var actualEntity = ent.Comp2?.Body ?? solutionEntityUid.Value;
                    var args = new EntityEffectReagentArgs(actualEntity, EntityManager, ent, solution, mostToRemove, proto, null, scale, soln.Value);

                    // RMC14 leave cancelled chemicals (cryometabolizing, thanatometabolizing) in blood
                    if (RMCChemicalEffect.IsMetabolismCancelled(args))
                    {
                        mostToRemove = FixedPoint2.Zero;
                        continue;
                    }

                    // do all effects, if conditions apply
                    foreach (var effect in entry.Effects)
                    {
                        if (!effect.ShouldApply(args, _random))
                            continue;

                        if (effect.ShouldLog)
                        {
                            _adminLogger.Add(
                                LogType.ReagentEffect,
                                effect.LogImpact,
                                $"Metabolism effect {effect.GetType().Name:effect}"
                                + $" of reagent {proto.LocalizedName:reagent}"
                                + $" applied on entity {actualEntity:entity}"
                                + $" at {Transform(actualEntity).Coordinates:coordinates}"
                            );
                        }

                        effect.Effect(args);
                    }

                    // RMC14 cm13 only uses up a dead mobs generated chemical when its dead processing ran or it was forced
                    if (isDead &&
                        !args.RMCProcessedDead &&
                        !RMCChemicalEffect.IsForcedWhenDead(args) &&
                        Array.Exists(entry.Effects, e => e is RMCChemicalEffect))
                    {
                        mostToRemove = FixedPoint2.Zero;
                    }
                }

                // remove a certain amount of reagent
                if (mostToRemove > FixedPoint2.Zero)
                {
                    solution.RemoveReagent(reagent, mostToRemove);

                    // We have processed a reagant, so count it towards the cap
                    reagents += 1;
                }
            }

            _solutionContainerSystem.UpdateChemicals(soln.Value);
        }
    }
}
