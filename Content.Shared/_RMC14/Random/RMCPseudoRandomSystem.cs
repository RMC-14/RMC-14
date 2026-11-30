using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Random;

public sealed partial class RMCPseudoRandomSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;

    public Xoroshiro64S GetXoroshiro64S(EntityUid ent)
    {
        long tick = _timing.CurTick.Value;
        tick <<= 32;
        tick |= (uint) GetNetEntity(ent).Id;
        return new Xoroshiro64S(tick);
    }

    public float Next(ref Xoroshiro64S xoroshiro, int min, int max)
    {
        return xoroshiro.Next(min, max);
    }

    public float NextFloat(ref Xoroshiro64S xoroshiro)
    {
        return xoroshiro.NextFloat();
    }

    public Angle NextAngle(ref Xoroshiro64S xoroshiro, Angle minValue, Angle maxValue)
    {
        return NextFloat(ref xoroshiro) * (maxValue - minValue) + minValue;
    }

    public bool Prob(ref Xoroshiro64S xoroshiro, float chance)
    {
        return NextFloat(ref xoroshiro) < chance;
    }
}
