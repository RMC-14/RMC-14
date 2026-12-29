using System.Numerics;
using Content.Client.Resources;
using Content.Shared.Popups;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;

namespace Content.Client._RMC14.Popups;

public sealed partial class RMCPopupDeluxeControl : Control
{
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _resource = default!;

    private const float OutlineThickness = 1f;
    private const float BurstHeight = 50f;
    private const float BurstShare = 0.08f;
    private const float CursorBurstHeight = 20f;
    private const float FadeInShare = 0.06f;
    private const float FadeOutShare = 0.3f;
    private const float FlightWidth = 125f;

    // lines touch each other if this is much lower
    private const float DriftHeight = 110f;

    private static readonly Color XenoColor = Color.FromHex("#C400FF");

    private readonly RMCPopupSystem _popup;
    private readonly SharedTransformSystem _transform;

    private readonly Font _smallFont;
    private readonly Font _mediumFont;
    private readonly Font _largeFont;

    private Vector2? _lastMouse;

    public RMCPopupDeluxeControl(RMCPopupSystem popup)
    {
        IoCManager.InjectDependencies(this);
        _popup = popup;
        _transform = _entity.System<SharedTransformSystem>();

        _smallFont = _resource.GetFont("/Fonts/NotoSans/NotoSans-Italic.ttf", 12);
        _mediumFont = _resource.GetFont("/Fonts/NotoSans/NotoSans-Italic.ttf", 14);
        _largeFont = _resource.GetFont("/Fonts/NotoSans/NotoSans-BoldItalic.ttf", 16);
    }

    public float GetRelativeHeight(PopupType type)
    {
        return (float) GetFont(type).GetLineHeight(1) / _smallFont.GetLineHeight(1);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_popup.Own.Lines.Count > 0)
            DrawLines(handle, _popup.Own, GetOwnStart());

        if (_popup.Cursor.Lines.Count > 0)
            DrawLines(handle, _popup.Cursor, GetCursorStart(), CursorBurstHeight);
        else
            _lastMouse = null;
    }

    public void DrawLines(
        DrawingHandleScreen handle,
        RMCPopupDeluxeStream stream,
        Vector2 start,
        float burstHeight = BurstHeight)
    {
        var look = _popup.Look;
        var scale = UIScale * look.Scale;
        foreach (var line in stream.Lines)
        {
            // only slows down going up so it bends outwards
            var progress = _popup.GetProgress(line);
            var up = burstHeight * (1 - MathF.Exp(-progress / BurstShare)) + DriftHeight * progress;
            var side = FlightWidth * look.Spread * line.Side * progress;

            var font = GetFont(line.Type);
            var size = handle.GetDimensions(font, line.Message, scale);
            var position = start + new Vector2(side, -up) * scale - size / 2;
            var alpha = Math.Clamp(Math.Min(progress / FadeInShare, (1 - progress) / FadeOutShare), 0f, 1f);
            var color = GetColor(line.Type).WithAlpha(alpha);
            var outline = new TextOutline(OutlineThickness, Color.Black.WithAlpha(alpha));
            handle.DrawString(font, position.Rounded(), line.Message, scale, color, outline);
        }
    }

    private Vector2 GetOwnStart()
    {
        // the game view is hidden in the lobby
        var view = _eye.MainViewport is Control { VisibleInTree: true } game ? game.GlobalPixelRect : GlobalPixelRect;
        if (_entity.TryGetComponent(_player.LocalEntity, out TransformComponent? xform) &&
            xform.MapID == _eye.CurrentEye.Position.MapId)
        {
            var start = _eye.WorldToScreen(_transform.GetWorldPosition(xform));
            if (view.Contains((Vector2i) start))
                return start;
        }

        // out of view like when driving or scoped in
        return view.Center;
    }

    private Vector2 GetCursorStart()
    {
        // stays where it was if the mouse leaves the window
        var mouse = _input.MouseScreenPosition;
        if (mouse.Window == Window?.Id)
            _lastMouse = mouse.Position;

        return _lastMouse ?? GetOwnStart();
    }

    private Font GetFont(PopupType type)
    {
        return type switch
        {
            PopupType.Medium or PopupType.MediumCaution => _mediumFont,
            PopupType.Large or PopupType.LargeCaution or PopupType.MediumXeno => _largeFont,
            _ => _smallFont,
        };
    }

    private static Color GetColor(PopupType type)
    {
        return type switch
        {
            PopupType.SmallCaution or PopupType.MediumCaution or PopupType.LargeCaution => Color.Red,
            PopupType.MediumXeno => XenoColor,
            _ => Color.White,
        };
    }
}
