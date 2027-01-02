using System.Linq;
using Content.Shared._RMC14.Armor;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Effects;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCFoamingReactionSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private RMCReactionIndicatorSystem _indicator = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<MobStateComponent>> _nearby = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<ExecuteEntityEffectEvent<RMCFoamingReactionEffect>>(OnFoamingReaction);
    }

    private void OnFoamingReaction(ref ExecuteEntityEffectEvent<RMCFoamingReactionEffect> args)
    {
        if (!_indicator.TryGetContext(args, out var context))
            return;

        var effect = args.Effect;
        var container = context.Container;
        var reactants = context.Reaction?.Reactants
            .Where(r => !r.Value.Catalyst)
            .Select(r => r.Key)
            .ToList();

        _nearby.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(container), effect.Range, _nearby);
        foreach (var mob in _nearby)
        {
            var chunk = _random.Pick(effect.Chunks);
            if (_random.Prob(effect.MissChance))
            {
                _popup.PopupEntity($"A large {chunk} of {_random.Pick(effect.Foams)} misses you narrowly!", mob, mob, PopupType.Medium);
                continue;
            }

            if (context.Created < effect.MinVolume)
                continue;

            var armorEv = new CMGetArmorEvent(effect.ArmorSlots);
            RaiseLocalEvent(mob, ref armorEv);
            if (_random.Prob(Math.Clamp(armorEv.Bio * effect.BioArmorMultiplier / 100f, 0, 1)))
            {
                _popup.PopupEntity($"Your gear protects you from {chunk} of foam and bubbles!", mob, mob, PopupType.Medium);
                continue;
            }

            if (context.Result == null)
                continue;

            var splash = new Solution();
            splash.AddReagent(context.Result, _random.Next(effect.MinSplash, effect.MaxSplash + 1));
            if (reactants is { Count: > 0 })
                splash.AddReagent(_random.Pick(reactants), _random.Next(effect.MinSplash, effect.MaxSplash + 1));

            var corrosive = _indicator.ContainsCorrosive(splash);
            _bloodstream.TryAddToChemicals((mob, null), splash);
            _audio.PlayPvs(effect.SplashSound, mob);
            _popup.PopupEntity($"Chemicals from {Name(container)} splash on you!", mob, mob, PopupType.LargeCaution);

            if (corrosive)
                _colorFlash.RaiseEffect(effect.CorrosiveFlashColor, new List<EntityUid> { mob }, Filter.Pvs(mob, entityManager: EntityManager));
        }
    }
}
