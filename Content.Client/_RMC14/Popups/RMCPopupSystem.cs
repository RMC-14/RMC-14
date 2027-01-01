using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Popups;
using Content.Shared.Popups;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Popups;

public sealed partial class RMCPopupSystem : SharedRMCPopupSystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public const float MinScale = 0.75f;
    public const float MaxScale = 2f;
    public const float MinSpeed = 0.5f;
    public const float MaxSpeed = 2f;
    public const float MaxSpread = 2f;

    private const int TestAmount = 5;

    public readonly RMCPopupDeluxeStream Own = new();
    public readonly RMCPopupDeluxeStream Cursor = new();

    private RMCPopupDeluxeControl _control = default!;
    private bool _enabled;
    private TimeSpan _lifetime;
    private RMCPopupDeluxeLook _savedLook;
    private TimeSpan _stagger;
    private RMCPopupDeluxeLook? _testLook;

    public RMCPopupDeluxeLook Look => _testLook ?? _savedLook;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<RMCPopupDeluxeEvent>(OnPopupDeluxe);
        SubscribeNetworkEvent<RMCPopupDeluxeOthersEvent>(OnPopupDeluxeOthers);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);

        // on the root so the hud and windows dont cover it
        _control = new RMCPopupDeluxeControl(this);
        _ui.RootControl.AddChild(_control);
        _overlay.AddOverlay(new RMCPopupDeluxeOverlay(_control));

        Subs.CVar(_config, RMCCVars.RMCPopupDeluxeEnabled, v => _enabled = v, true);
        Subs.CVar(_config, RMCCVars.RMCPopupDeluxeLifetime, v => _lifetime = TimeSpan.FromSeconds(v), true);
        Subs.CVar(_config, RMCCVars.RMCPopupDeluxeScale, _ => UpdateLook());
        Subs.CVar(_config, RMCCVars.RMCPopupDeluxeSpeed, _ => UpdateLook());
        Subs.CVar(_config, RMCCVars.RMCPopupDeluxeSpread, _ => UpdateLook());
        Subs.CVar(_config, RMCCVars.RMCPopupDeluxeStagger, v => _stagger = TimeSpan.FromSeconds(v), true);
        UpdateLook();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _ui.RootControl.RemoveChild(_control);
        _overlay.RemoveOverlay<RMCPopupDeluxeOverlay>();
    }

    private void OnPopupDeluxe(RMCPopupDeluxeEvent ev)
    {
        ShowOwn(ev.Message, ev.Type, ev.Cursor);
    }

    private void OnPopupDeluxeOthers(RMCPopupDeluxeOthersEvent ev)
    {
        if (TryGetEntity(ev.Target, out var target))
            ShowOver(ev.Message, target.Value, ev.Type);
    }

    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        Own.Clear();
        Cursor.Clear();
    }

    protected override void ShowTarget(
        string? message,
        EntityUid target,
        EntityUid? user,
        PopupType type,
        bool cursor)
    {
        // the server sends the ones somebody else causes
        if (message == null || target != user || target != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        ShowOwn(message, type, cursor);
    }

    protected override void ShowOthers(string? message, EntityUid target, EntityUid? user, PopupType type)
    {
        if (message == null || user == null || user == target)
            return;

        if (user == _player.LocalEntity && _timing.IsFirstTimePredicted && ShouldPopup(target))
            ShowOver(message, target, type);
    }

    private void UpdateLook()
    {
        // the engine throws if letters are way too big
        _savedLook = new RMCPopupDeluxeLook(
            Math.Clamp(_config.GetCVar(RMCCVars.RMCPopupDeluxeScale), MinScale, MaxScale),
            Math.Clamp(_config.GetCVar(RMCCVars.RMCPopupDeluxeSpeed), MinSpeed, MaxSpeed),
            Math.Clamp(_config.GetCVar(RMCCVars.RMCPopupDeluxeSpread), 0, MaxSpread));
    }

    public void SetPopupsSuppressed(bool suppressed)
    {
        _control.Visible = !suppressed;
    }

    public void ShowTest(RMCPopupDeluxeLook look)
    {
        _testLook = look;
        for (var i = 1; i <= TestAmount; i++)
        {
            var type = i % 2 == 0 ? PopupType.SmallCaution : PopupType.Small;
            QueueLine(Own, Loc.GetString("rmc-popup-deluxe-test", ("number", i)), type);
        }
    }

    public float GetProgress(RMCPopupDeluxeLine line)
    {
        // 0 when it starts and 1 when its gone
        return (float) ((_timing.RealTime - line.StartedAt) * Look.Speed / _lifetime);
    }

    private void ShowOwn(string message, PopupType type, bool cursor)
    {
        if (_enabled)
            QueueLine(cursor ? Cursor : Own, message, type);
        else if (cursor)
            Popup.PopupCursor(message, type);
        else if (_player.LocalEntity is { } ent)
            Popup.PopupEntity(message, ent, type);
    }

    private void ShowOver(string message, EntityUid target, PopupType type)
    {
        if (TerminatingOrDeleted(target))
            return;

        if (_enabled)
            QueueLine(EnsureComp<RMCPopupDeluxeComponent>(target).Stream, message, type);
        else
            Popup.PopupEntity(message, target, type);
    }

    private void QueueLine(RMCPopupDeluxeStream stream, string message, PopupType type)
    {
        // the last line you see should be what happened last
        stream.Waiting.Remove((message, type));
        stream.Waiting.Add((message, type));
    }

    private void UpdateStream(RMCPopupDeluxeStream stream)
    {
        while (stream.Lines.TryPeek(out var oldest) && GetProgress(oldest) >= 1)
        {
            stream.Lines.Dequeue();
        }

        if (stream.Waiting.Count == 0)
            return;

        var (message, type) = stream.Waiting[0];
        var time = _timing.RealTime;
        if ((time - stream.LastLineAt) * Look.Speed < _stagger * _control.GetRelativeHeight(type))
            return;

        stream.Waiting.RemoveAt(0);
        stream.LastLineAt = time;

        // random but never close to the last one so they dont stack
        stream.Side += stream.Lines.Count == 0 ? _random.NextFloat(0f, 2f) : _random.NextFloat(1f, 1.5f);
        if (stream.Side > 1)
            stream.Side -= 2;

        stream.Lines.Enqueue(new RMCPopupDeluxeLine(message, type, time, stream.Side));
    }

    public override void FrameUpdate(float frameTime)
    {
        UpdateStream(Own);
        UpdateStream(Cursor);

        if (Own.Empty)
            _testLook = null;

        var query = AllEntityQuery<RMCPopupDeluxeComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            UpdateStream(comp.Stream);

            // or it would follow somebody who just cloaked
            if (comp.Stream.Empty || !ShouldPopup(uid))
                RemCompDeferred(uid, comp);
        }
    }
}

public readonly record struct RMCPopupDeluxeLook(float Scale, float Speed, float Spread);
