using System.Numerics;
using Robust.Client.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._RMC14.TacticalMap.Controls;

public sealed partial class TacticalMapControl
{
    private const int DeathTextureSize = 16;
    private const float DeathCrossWidth = 1.4f;
    private const float DeathOutlineWidth = 2.8f;
    private const float DeathSizeScale = 1.1f;
    private const int HeatRadius = 7;
    private const float HeatMinPeak = 2f;
    private const float HeatMaxAlpha = 0.75f;

    private static readonly Color HeatLowColor = Color.FromHex("#FFD24A");
    private static readonly Color HeatHighColor = Color.FromHex("#E0201B");
    private static readonly Color XenoHeatLowColor = Color.FromHex("#D69CFF");
    private static readonly Color XenoHeatHighColor = Color.FromHex("#7A1FE0");
    private static Texture? _deathTexture;

    private readonly List<TacticalMapDeathMarker> _deaths = new();
    private readonly List<TacticalMapHeatPoint> _heatPoints = new();
    private Texture? _heatTexture;

    public void SetDeaths(IReadOnlyList<TacticalMapDeathMarker> deaths)
    {
        _deaths.Clear();
        _deaths.AddRange(deaths);
    }

    public void SetHeatmap(List<TacticalMapHeatPoint> points)
    {
        if (_heatPoints.Count == points.Count)
        {
            var same = true;
            for (var i = 0; i < points.Count && same; i++)
            {
                same = _heatPoints[i] == points[i];
            }

            if (same)
                return;
        }

        _heatPoints.Clear();
        _heatPoints.AddRange(points);
        ClearHeatTexture();
    }

    private void ClearHeatTexture()
    {
        DisposeTexture(_heatTexture);
        _heatTexture = null;
    }

    private void DrawHeatmap(DrawingHandleScreen handle, UIBox2 rect)
    {
        if (_heatPoints.Count == 0)
            return;

        _heatTexture ??= BuildHeatTexture();
        handle.DrawTextureRect(_heatTexture, rect);
    }

    private void DrawDeaths(DrawingHandleScreen handle)
    {
        if (_deaths.Count == 0)
            return;

        _deathTexture ??= BuildDeathTexture();
        var length = GetBlipSize() * DeathSizeScale;
        var size = new Vector2(length, length);
        foreach (var death in _deaths)
        {
            var center = IndicesToPixelCenter(death.Indices);
            handle.DrawTextureRect(_deathTexture, UIBox2.FromDimensions(center - size / 2f, size), death.Color);
        }
    }

    private Texture BuildHeatTexture()
    {
        var values = new float[_width * _height];
        var xenoValues = new float[_width * _height];
        var peak = HeatMinPeak;
        foreach (var point in _heatPoints)
        {
            var centerX = point.Indices.X - _min.X;
            var centerY = _height - 1 - (point.Indices.Y - _min.Y);
            for (var dy = -HeatRadius; dy <= HeatRadius; dy++)
            {
                for (var dx = -HeatRadius; dx <= HeatRadius; dx++)
                {
                    var x = centerX + dx;
                    var y = centerY + dy;
                    var falloff = 1f - (dx * dx + dy * dy) / (float) (HeatRadius * HeatRadius);
                    if (falloff <= 0f || x < 0 || y < 0 || x >= _width || y >= _height)
                        continue;

                    var index = y * _width + x;
                    var value = falloff * falloff;
                    values[index] += value;
                    if (point.Xeno)
                        xenoValues[index] += value;

                    peak = MathF.Max(peak, values[index]);
                }
            }
        }

        using var image = new Image<Rgba32>(_width, _height);
        for (var y = 0; y < _height; y++)
        {
            for (var x = 0; x < _width; x++)
            {
                var value = values[y * _width + x];
                var heat = value / peak;

                // blends between both where xenos & others died in the same place
                var xeno = value > 0f ? Math.Clamp(xenoValues[y * _width + x] / value, 0f, 1f) : 0f;
                var color = Color.InterpolateBetween(
                    Color.InterpolateBetween(HeatLowColor, HeatHighColor, heat),
                    Color.InterpolateBetween(XenoHeatLowColor, XenoHeatHighColor, heat),
                    xeno);

                image[x, y] = ToRgba(color.WithAlpha(MathF.Min(1f, heat * 2f) * HeatMaxAlpha));
            }
        }

        return Texture.LoadFromImage(image, loadParameters: FilteredTexture);
    }

    // white so it can be tinted, the outline stays black
    private static Texture BuildDeathTexture()
    {
        using var image = new Image<Rgba32>(DeathTextureSize, DeathTextureSize);
        var white = ToRgba(Color.White);
        var black = ToRgba(Color.Black);
        for (var y = 1; y < DeathTextureSize - 1; y++)
        {
            for (var x = 1; x < DeathTextureSize - 1; x++)
            {
                var distance = Math.Min(Math.Abs(x - y), Math.Abs(x + y - (DeathTextureSize - 1))) / MathF.Sqrt(2f);
                var inside = x > 1 && y > 1 && x < DeathTextureSize - 2 && y < DeathTextureSize - 2;
                if (inside && distance <= DeathCrossWidth)
                    image[x, y] = white;
                else if (distance <= DeathOutlineWidth)
                    image[x, y] = black;
            }
        }

        return Texture.LoadFromImage(image, loadParameters: FilteredTexture);
    }
}
