using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._RMC14.Xenonids.Effects;

public static class XenoOverlayDrawing
{
    public const string GreyscaleShader = "RMCXenoTelegraphUnready";
    public const float CircleThickness = 0.05f;
    private const float CircleDashLength = 0.5f;
    private const float CircleGapLength = 0.3f;
    private const float CircleMaxPieceLength = 0.25f;
    private const float TailStart = 0.5f;

    public static void DrawDashedCircle(DrawingHandleWorld handle, Vector2 center, float radius, Color color, float thickness = CircleThickness, float rotation = 0f)
    {
        if (radius <= 0f)
            return;

        var step = CircleDashLength + CircleGapLength;
        var dashes = Math.Max(4, (int) MathF.Round(MathF.Tau * radius / step));
        var dashAngle = MathF.Tau / dashes * (CircleDashLength / step);
        var pieces = Math.Max(1, (int) MathF.Ceiling(dashAngle * radius / CircleMaxPieceLength));

        for (var i = 0; i < dashes; i++)
        {
            var start = rotation + MathF.Tau / dashes * i;
            var previous = center + new Vector2(MathF.Cos(start), MathF.Sin(start)) * radius;
            for (var j = 1; j <= pieces; j++)
            {
                var angle = start + dashAngle * j / pieces;
                var next = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
                DrawSegment(handle, previous, next, color, thickness);
                previous = next;
            }
        }
    }

    public static void DrawDashedPath(DrawingHandleWorld handle, IReadOnlyList<Vector2> points, Color color, float thickness = CircleThickness)
    {
        var phase = 0f;
        for (var i = 1; i < points.Count; i++)
        {
            phase = DrawDashedLine(handle, points[i - 1], points[i], color, thickness, phase);
        }
    }

    public static float DrawDashedLine(DrawingHandleWorld handle, Vector2 from, Vector2 to, Color color, float thickness = CircleThickness, float phase = 0f)
    {
        var length = Vector2.Distance(from, to);
        if (length <= 0.001f)
            return phase;

        var direction = (to - from) / length;
        var step = CircleDashLength + CircleGapLength;
        for (var start = -phase; start < length; start += step)
        {
            var near = Math.Max(0f, start);
            var far = Math.Min(length, start + CircleDashLength);
            if (far > near)
                DrawSegment(handle, from + direction * near, from + direction * far, color, thickness);
        }

        return (phase + length) % step;
    }

    public static void DrawTail(
        DrawingHandleWorld handle,
        Vector2 start,
        Angle rotation,
        float length,
        Texture segment,
        Texture tip,
        Color? color = null,
        float extended = 1f)
    {
        var direction = rotation.ToWorldVec();
        var near = Math.Min(TailStart, length - 0.5f);
        var texture = tip;
        for (var far = MathHelper.Lerp(near, length, extended); far > near; far -= 1f)
        {
            // crops the piece closest to the xeno
            var cut = Math.Max(0f, near - (far - 1f));
            var center = start + direction * (far - 0.5f);
            var box = new Box2(-0.5f, -0.5f, 0.5f, 0.5f - cut).Translated(center);
            var region = new UIBox2(0f, cut * texture.Height, texture.Width, texture.Height);
            handle.DrawTextureRectRegion(texture, new Box2Rotated(box, rotation, center), color, region);
            texture = segment;
        }
    }

    public static void DrawSegment(DrawingHandleWorld handle, Vector2 from, Vector2 to, Color color, float thickness)
    {
        var delta = to - from;
        if (delta.LengthSquared() <= 0f || thickness <= 0f)
        {
            handle.DrawLine(from, to, color);
            return;
        }

        var half = thickness * 0.5f;
        if (Math.Abs(delta.X) < 0.001f)
        {
            var x = from.X;
            var minY = Math.Min(from.Y, to.Y);
            var maxY = Math.Max(from.Y, to.Y);
            var box = new Box2(new Vector2(x - half, minY), new Vector2(x + half, maxY));
            handle.DrawRect(box, color);
            return;
        }

        if (Math.Abs(delta.Y) < 0.001f)
        {
            var y = from.Y;
            var minX = Math.Min(from.X, to.X);
            var maxX = Math.Max(from.X, to.X);
            var box = new Box2(new Vector2(minX, y - half), new Vector2(maxX, y + half));
            handle.DrawRect(box, color);
            return;
        }

        var length = delta.Length();
        var mid = (from + to) * 0.5f;
        var angle = delta.ToAngle();
        var rect = new Box2(-length / 2f, -half, length / 2f, half);
        var rotated = new Box2Rotated(rect.Translated(mid), angle, mid);
        handle.DrawRect(rotated, color);
    }
}
