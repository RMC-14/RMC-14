using System.Numerics;
using Content.Shared.EntityEffects;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Spawners;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCLuminescentReactionSystem : EntitySystem
{
    [Dependency] private RMCReactionIndicatorSystem _indicator = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<ExecuteEntityEffectEvent<RMCLuminescentReactionEffect>>(OnLuminescentReaction);
    }

    private void OnLuminescentReaction(ref ExecuteEntityEffectEvent<RMCLuminescentReactionEffect> args)
    {
        if (!_indicator.TryGetContext(args, out var context))
            return;

        var effect = args.Effect;
        var container = context.Container;
        if (_random.Prob(effect.PopupChance))
            _popup.PopupEntity($"{Name(container)} starts to glow!", container, PopupType.Small);

        var amount = Math.Max(1f, context.Created.Float() * effect.AmountMultiplier);
        var squareAmount = MathF.Sqrt(amount);
        var fuel = TimeSpan.FromMinutes(-150f / squareAmount - 2f * MathF.Sqrt(amount + 2000f) + 120f);
        var range = Math.Clamp(squareAmount - effect.RangeOffset, effect.MinRange, effect.MaxRange);
        var energy = MathF.Min(effect.EnergyPerRoot * squareAmount + effect.BaseEnergy, effect.MaxEnergy);

        var light = SpawnAttachedTo(effect.Glow, new EntityCoordinates(container, Vector2.Zero));
        _pointLight.SetRadius(light, range);
        _pointLight.SetEnergy(light, energy);
        _pointLight.SetColor(light, _indicator.GetBurnColor(context.Result, effect.FallbackColor));

        var despawn = EnsureComp<TimedDespawnComponent>(light);
        despawn.Lifetime = (float) (fuel > effect.MinLifetime ? fuel : effect.MinLifetime).TotalSeconds;
    }
}
