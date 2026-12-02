namespace Content.Client._RMC14.TacticalMap;

public sealed class TacticalMapTrail(NetEntity entity, Color color)
{
    public readonly NetEntity Entity = entity;
    public readonly Color Color = color;
    public readonly List<float> Times = new();
    public readonly List<Vector2i> Positions = new();

    public void Add(float time, Vector2i position)
    {
        Times.Add(time);
        Positions.Add(position);
    }
}
