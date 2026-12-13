using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Xenonids.JoinXeno;

/// <summary>
/// For use when joining from outside the game, i.e. from the lobby
/// </summary>
[Serializable, NetSerializable]
public sealed class JoinLarvaQueueRequest : EntityEventArgs;
