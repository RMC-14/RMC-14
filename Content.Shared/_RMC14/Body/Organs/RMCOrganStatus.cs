using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     how hurt an organ is with each step worse than the last
/// </summary>
[Serializable, NetSerializable]
public enum RMCOrganStatus : byte
{
    Healthy,

    // barely hurt, only shows up on a close look
    LittleBruised,
    Bruised,
    Broken,
}
