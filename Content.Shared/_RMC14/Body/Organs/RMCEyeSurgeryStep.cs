using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     the next step eye surgery has to do and the last one fixes the eyes
/// </summary>
[Serializable, NetSerializable]
public enum RMCEyeSurgeryStep : byte
{
    Cut,
    ClampBleeders,
    Retract,
    FixVeins,
    Cauterize,
}
