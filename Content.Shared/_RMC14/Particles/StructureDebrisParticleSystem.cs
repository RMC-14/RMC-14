using Content.Shared.Damage;
using Content.Shared.Projectiles;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Particles;

public sealed class StructureDebrisParticleSystem : EntitySystem
{
    [Dependency] private readonly RMCParticleEffectSystem _particleEffects = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private static readonly ProtoId<ParticleEffectPrototype> HitSmoke = "RMCImpactSmoke";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ParticleDebrisComponent, DamageChangedEvent>(OnDamageChanged);
    }

    private void OnDamageChanged(Entity<ParticleDebrisComponent> ent, ref DamageChangedEvent args)
    {
        if (ent.Comp.Effect is not { } debris ||
            !args.DamageIncreased ||
            args.Origin is not { } origin ||
            origin == ent.Owner ||
            (args.Tool is { } tool && HasComp<ProjectileComponent>(tool)))
        {
            return;
        }

        var coords = _transform.GetMapCoordinates(ent);
        Angle? direction = null;
        if (TryComp(origin, out TransformComponent? originXform))
        {
            var diff = _transform.GetWorldPosition(originXform) - coords.Position;
            if (diff.LengthSquared() > 0.0001f)
                direction = diff.ToAngle();
        }
        var ev = new RMCParticleEffectEvent(new List<ProtoId<ParticleEffectPrototype>> { debris, HitSmoke }, coords, direction);
        if (_particleEffects.IsPredictedMeleeDamage(ent, origin, args.Tool))
            _particleEffects.PlayPredicted(ev, origin);
        else
            _particleEffects.PlayPvs(ev);
    }
}
