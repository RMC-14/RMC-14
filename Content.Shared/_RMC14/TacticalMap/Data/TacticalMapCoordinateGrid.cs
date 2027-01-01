using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.TacticalMap;

[DataRecord]
[Serializable, NetSerializable]
public readonly partial record struct TacticalMapCoordinateGrid(bool Enabled, int CellSize)
{
    public const int MinCellSize = 1;
    public const int MaxCellSize = 1024;
    public const int DefaultCellSize = 32;

    public static readonly TacticalMapCoordinateGrid Default = new(false, DefaultCellSize);

    public TacticalMapCoordinateGrid Clamped(Vector2i mapSize)
    {
        return this with { CellSize = TacticalMapCoordinateGridLayout.Create(mapSize, CellSize).CellSize };
    }
}
