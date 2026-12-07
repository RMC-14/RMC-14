using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Body.Limbs;

[Flags]
[Serializable, NetSerializable]
public enum RMCLimbFlags : byte
{
    None = 0,

    Broken = 1 << 0,

    Splinted = 1 << 1,

    Nanosplinted = 1 << 2,
}
