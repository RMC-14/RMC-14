using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination;

[DataDefinition]
public sealed partial class RMCHallucinationVisual
{
    [DataField(required: true)]
    public EntProtoId Prototype;

    [DataField]
    public TimeSpan Duration;

    public RMCHallucinationVisual()
    {
    }

    public RMCHallucinationVisual(EntProtoId prototype, TimeSpan duration)
    {
        Prototype = prototype;
        Duration = duration;
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationRandomVisual
{
    [DataField(required: true)]
    public EntProtoId Prototype;

    [DataField]
    public List<string> States = new();

    public RMCHallucinationRandomVisual()
    {
    }

    public RMCHallucinationRandomVisual(EntProtoId prototype, List<string> states)
    {
        Prototype = prototype;
        States = states;
    }

    public static RMCHallucinationRandomVisual Blood()
    {
        var states = new List<string>();
        for (var i = 1; i <= 7; i++)
        {
            states.Add($"mfloor{i}");
        }

        return new RMCHallucinationRandomVisual("RMCHallucinationBlood", states);
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationMovingXeno
{
    [DataField(required: true)]
    public EntProtoId Prototype;

    [DataField]
    public float Speed = 5;

    public RMCHallucinationMovingXeno()
    {
    }

    public RMCHallucinationMovingXeno(EntProtoId prototype, float speed)
    {
        Prototype = prototype;
        Speed = speed;
    }
}

[DataDefinition]
public sealed partial class RMCHallucinationSound
{
    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    [DataField]
    public bool Twice;

    public RMCHallucinationSound()
    {
    }

    public RMCHallucinationSound(SoundSpecifier sound, bool twice = false)
    {
        Sound = sound;
        Twice = twice;
    }
}

public static class RMCHallucinationDefaults
{
    public static List<RMCHallucinationVisual> Explosion()
    {
        return new List<RMCHallucinationVisual>
        {
            new("RMCExplosionEffectGrenadeShockWave", TimeSpan.FromSeconds(0.5)),
            new("CMExplosionEffectGrenade", TimeSpan.FromSeconds(0.6)),
        };
    }
}
