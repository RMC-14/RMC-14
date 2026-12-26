using System.Globalization;
using System.Numerics;
using System.Text;
using Content.Shared._RMC14.TacticalMap;
using Robust.Client.Graphics;

namespace Content.Client._RMC14.TacticalMap.Controls;

public sealed partial class TacticalMapControl
{
    private readonly Dictionary<int, string> _columnNames = new();
    private readonly Dictionary<int, string> _rowNames = new();
    private string _coordinateAlphabet = string.Empty;
    private TacticalMapCoordinateGrid _publishedCoordinateGrid = TacticalMapCoordinateGrid.Default;

    public Vector2i MapSize => new(_width, _height);

    private float CoordinateHeaderSize => 18f * UIScale;

    public void SetCoordinateGridDraft(TacticalMapCoordinateGrid grid)
    {
        if (Draft is not { } draft)
            return;

        var wasEnabled = GetCoordinateGrid().Enabled;
        draft.SetCoordinateGrid(grid);
        if (wasEnabled != grid.Enabled)
            ClampView();

        NotifyDraftChanged();
    }

    private TacticalMapCoordinateGrid GetCoordinateGrid()
    {
        return Draft?.CoordinateGrid ?? _publishedCoordinateGrid;
    }

    private bool TryGetCoordinateGridLayout(UIBox2 rect, out TacticalMapCoordinateGridLayout layout, out Vector2 cell)
    {
        layout = default;
        cell = default;
        var grid = GetCoordinateGrid();
        if (!grid.Enabled)
            return false;

        layout = TacticalMapCoordinateGridLayout.Create(MapSize, grid.CellSize);
        cell = layout.CellDimensions * PixelsPerTile;
        return cell.X >= CoordinateHeaderSize && cell.Y >= CoordinateHeaderSize &&
            rect.Right > 0f && rect.Bottom > 0f && rect.Left < PixelWidth && rect.Top < PixelHeight;
    }

    private void DrawCoordinateGrid(DrawingHandleScreen handle, UIBox2 rect,
        TacticalMapCoordinateGridLayout layout, Vector2 cell)
    {
        _coordinateGridShader.SetParameter("grid_cells", new Vector2(layout.Columns, layout.Rows));
        _coordinateGridShader.SetParameter("cell_pixels", cell);
        handle.UseShader(_coordinateGridShader);
        handle.DrawRect(rect, Color.White);
        handle.UseShader(null);
    }

    private void DrawCoordinateHeaders(DrawingHandleScreen handle, UIBox2 rect,
        TacticalMapCoordinateGridLayout layout, Vector2 cell)
    {
        var alphabet = Loc.GetString("rmc-tactical-map-coordinate-grid-alphabet");
        if (alphabet.Length < 2)
            return;

        if (alphabet != _coordinateAlphabet)
        {
            _coordinateAlphabet = alphabet;
            _columnNames.Clear();
        }

        var font = GetLabelFont(1.5f);
        var firstColumn = Math.Max(0, (int) MathF.Floor(-rect.Left / cell.X));
        var lastColumn = Math.Min(layout.Columns - 1, (int) MathF.Floor((PixelWidth - rect.Left) / cell.X));
        var headerY = Math.Max(CoordinateHeaderSize / 2f, rect.Top - CoordinateHeaderSize / 2f);
        for (var column = firstColumn; column <= lastColumn; column++)
        {
            if (!_columnNames.TryGetValue(column, out var name))
            {
                var label = new StringBuilder();
                for (var index = column; index >= 0; index = index / alphabet.Length - 1)
                    label.Insert(0, alphabet[index % alphabet.Length]);

                _columnNames[column] = name = label.ToString();
            }

            var x = rect.Left + (column + 0.5f) * cell.X;
            DrawCoordinateHeader(handle, font, new Vector2(x, headerY), name);
        }

        var firstRow = Math.Max(0, (int) MathF.Floor(-rect.Top / cell.Y));
        var lastRow = Math.Min(layout.Rows - 1, (int) MathF.Floor((PixelHeight - rect.Top) / cell.Y));
        var headerX = Math.Max(CoordinateHeaderSize / 2f, rect.Left - CoordinateHeaderSize / 2f);
        for (var row = firstRow; row <= lastRow; row++)
        {
            if (!_rowNames.TryGetValue(row, out var name))
                _rowNames[row] = name = (row + 1).ToString(CultureInfo.InvariantCulture);

            var y = rect.Top + (row + 0.5f) * cell.Y;
            DrawCoordinateHeader(handle, font, new Vector2(headerX, y), name);
        }
    }

    private void DrawCoordinateHeader(DrawingHandleScreen handle, Font font, Vector2 center, string name)
    {
        var size = handle.GetDimensions(font, name, UIScale);
        var position = center - size / 2f;
        if (position.X < 1f || position.Y < 1f ||
            position.X + size.X + 1f > PixelWidth || position.Y + size.Y + 1f > PixelHeight)
        {
            return;
        }

        handle.DrawRect(UIBox2.FromDimensions(position - Vector2.One, size + new Vector2(2)), Color.Black.WithAlpha(0.7f));
        handle.DrawString(font, position, name, UIScale, Color.White);
    }
}
