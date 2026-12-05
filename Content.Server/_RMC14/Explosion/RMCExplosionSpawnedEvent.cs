using System.Numerics;

namespace Content.Server._RMC14.Explosion;

[ByRefEvent]
public readonly record struct RMCExplosionSpawnedEvent(string? ParticlesOverride, Vector2? Direction);
