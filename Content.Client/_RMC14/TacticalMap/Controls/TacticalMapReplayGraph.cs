using System.Numerics;
using Content.Shared._RMC14.TacticalMap;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._RMC14.TacticalMap.Controls;

public readonly record struct TacticalMapReplaySeries(Color Color, List<int> Counts);

public sealed class TacticalMapReplayGraph : Control, ITacticalMapThemed
{
    private const int MaxColumns = 400;
    private const float ColumnWidth = 2f;
    private const float LineThickness = 1.5f;
    private const float FillAlpha = 0.15f;
    private const float Padding = 3f;

    private readonly List<TacticalMapReplaySeries> _series = new();
    private readonly List<Vector2> _line = new();
    private readonly List<Vector2> _fill = new();
    private IReadOnlyList<TacticalMapReplayFrame> _frames = Array.Empty<TacticalMapReplayFrame>();
    private TacticalMapTheme _theme = TacticalMapTheme.Marine;
    private float _start;
    private float _end;
    private int _max;

    public void SetData(
        IReadOnlyList<TacticalMapReplayFrame> frames,
        IReadOnlyList<TacticalMapReplaySeries> series,
        float start,
        float end)
    {
        _frames = frames;
        _start = start;
        _end = end;
        _max = 0;
        _series.Clear();
        foreach (var entry in series)
        {
            _series.Add(entry);
            foreach (var count in entry.Counts)
            {
                _max = Math.Max(_max, count);
            }
        }
    }

    public void ApplyTheme(TacticalMapTheme theme)
    {
        _theme = theme;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var box = UIBox2.FromDimensions(Vector2.Zero, PixelSize);
        handle.DrawRect(box, _theme.Surface);
        foreach (var series in _series)
        {
            DrawSeries(handle, series);
        }

        handle.DrawRect(box, _theme.Border, false);
    }

    private void DrawSeries(DrawingHandleScreen handle, TacticalMapReplaySeries series)
    {
        var columns = Math.Min(MaxColumns, (int) (PixelWidth / ColumnWidth));
        if (_max <= 0 || columns < 2 || _end <= _start)
            return;

        var padding = Padding * UIScale;
        var bottom = PixelHeight - padding;
        var height = bottom - padding;
        var half = LineThickness * UIScale / 2f;
        var frame = -1;
        _line.Clear();
        _fill.Clear();
        for (var column = 0; column <= columns; column++)
        {
            var progress = column / (float) columns;
            var time = _start + (_end - _start) * progress;
            while (frame + 1 < series.Counts.Count && _frames[frame + 1].Time <= time)
            {
                frame++;
            }

            var count = frame >= 0 ? series.Counts[frame] : 0;
            var x = PixelWidth * progress;
            var y = bottom - height * count / _max;
            _line.Add(new Vector2(x, y - half));
            _line.Add(new Vector2(x, y + half));
            _fill.Add(new Vector2(x, y));
            _fill.Add(new Vector2(x, bottom));
        }

        // DrawPrimitives treats colours as linear
        var color = Color.ToSrgb(series.Color);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _fill, color.WithAlpha(FillAlpha));
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _line, color);
    }
}
