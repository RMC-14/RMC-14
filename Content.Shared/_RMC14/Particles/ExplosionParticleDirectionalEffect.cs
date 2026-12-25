using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Particles;

[DataDefinition]
public sealed partial class ExplosionParticleDirectionalEffect
{
    [DataField(required: true)]
    public ProtoId<ParticleEffectPrototype> Effect;

    [DataField]
    public float Offset;

    [DataField]
    public Angle Angle;
}
