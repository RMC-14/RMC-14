using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.TacticalMap;

[Serializable, NetSerializable]
public sealed class TacticalMapReplayHeaderEvent(int requestId, List<TacticalMapReplayMap> maps) : EntityEventArgs
{
    public readonly int RequestId = requestId;
    public readonly List<TacticalMapReplayMap> Maps = maps;
}

[Serializable, NetSerializable]
public sealed class TacticalMapReplayChunkEvent(
    int requestId,
    int mapIndex,
    List<TacticalMapReplayFrame> frames,
    List<TacticalMapReplayCanvas> canvases) : EntityEventArgs
{
    public readonly int RequestId = requestId;
    public readonly int MapIndex = mapIndex;
    public readonly List<TacticalMapReplayFrame> Frames = frames;
    public readonly List<TacticalMapReplayCanvas> Canvases = canvases;
}

[Serializable, NetSerializable]
public sealed class TacticalMapReplayAckEvent(int requestId) : EntityEventArgs
{
    public readonly int RequestId = requestId;
}

[Serializable, NetSerializable]
public sealed class TacticalMapReplayCancelEvent(int requestId) : EntityEventArgs
{
    public readonly int RequestId = requestId;
}

[Serializable, NetSerializable]
public sealed class TacticalMapReplayMap(
    NetEntity map,
    string name,
    List<TacticalMapReplayChannel> channels,
    List<SpriteSpecifier.Rsi> icons,
    List<TacticalMapReplayEntity> entities,
    List<TacticalMapReplayDeath> deaths,
    int frameCount,
    int canvasCount)
{
    public readonly NetEntity Map = map;
    public readonly string Name = name;
    public readonly List<TacticalMapReplayChannel> Channels = channels;
    public readonly List<SpriteSpecifier.Rsi> Icons = icons;
    public readonly List<TacticalMapReplayEntity> Entities = entities;
    public readonly List<TacticalMapReplayDeath> Deaths = deaths;
    public readonly int FrameCount = frameCount;
    public readonly int CanvasCount = canvasCount;
}

[Serializable, NetSerializable]
public readonly record struct TacticalMapReplayChannel(string Name, Color Color, bool HasBlips);

[Serializable, NetSerializable]
public readonly record struct TacticalMapReplayEntity(int Entity, string? Name, string? Role, bool Mob, bool Xeno);

[Serializable, NetSerializable]
public readonly record struct TacticalMapReplayDeath(
    float Time,
    int Entity,
    short X,
    short Y,
    ushort Background,
    uint Color,
    byte Channel);

[Serializable, NetSerializable]
public readonly record struct TacticalMapReplayCanvas(
    float Time,
    int Channel,
    List<TacticalMapStroke> Strokes,
    Dictionary<Vector2i, TacticalMapLabelData> Labels,
    TacticalMapCoordinateGrid CoordinateGrid);

[Serializable, NetSerializable]
public readonly record struct TacticalMapReplayFrame(float Time, List<TacticalMapReplayBlip> Blips);

[Serializable, NetSerializable]
public readonly record struct TacticalMapReplayBlip(
    int Entity,
    short X,
    short Y,
    ushort Icon,
    ushort Background,
    uint Color,
    byte Flags,
    byte Channel)
{
    public const ushort NoBackground = ushort.MaxValue;
}
