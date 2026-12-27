using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Xenonids.Effects;

[Serializable, NetSerializable]
public enum XenoTelegraphPerimeterVisuals : byte
{
    Edges,
}

[Serializable, NetSerializable]
public enum XenoTelegraphPerimeterLayers : byte
{
    Base,
}

[Flags]
[Serializable, NetSerializable]
public enum XenoTelegraphPerimeterEdges : byte
{
    None = 0,
    North = 1 << 0,
    South = 1 << 1,
    East = 1 << 2,
    West = 1 << 3,
}
