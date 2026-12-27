namespace Content.Client._RMC14.Xenonids.Targeting;

public enum XenoTelegraphPerimeterLayers : byte
{
    Base,
}

[Flags]
public enum XenoTelegraphPerimeterEdges : byte
{
    None = 0,
    North = 1 << 0,
    South = 1 << 1,
    East = 1 << 2,
    West = 1 << 3,
}
