using Content.Shared._RMC14.Communications;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared._RMC14.Tools;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Sensor;

public sealed partial class SensorTowerSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<TacticalMapCollectRevealsEvent>(OnTacticalMapCollectReveals);

        SubscribeLocalEvent<SensorTowerComponent, MapInitEvent>(OnSensorTowerMapInit);
        SubscribeLocalEvent<SensorTowerComponent, InteractUsingEvent>(OnSensorTowerInteractUsing);
        SubscribeLocalEvent<SensorTowerComponent, InteractHandEvent>(OnSensorTowerInteractHand);
        SubscribeLocalEvent<SensorTowerComponent, ExaminedEvent>(OnSensorTowerExamined);
        SubscribeLocalEvent<SensorTowerComponent, SensorTowerRepairDoAfterEvent>(OnSensorTowerRepairDoAfter);
        SubscribeLocalEvent<SensorTowerComponent, SensorTowerDestroyDoAfterEvent>(OnSensorTowerDestroyDoAfter);
    }

    private void OnTacticalMapCollectReveals(ref TacticalMapCollectRevealsEvent ev)
    {
        var towers = EntityQueryEnumerator<SensorTowerComponent, TransformComponent>();
        while (towers.MoveNext(out var uid, out var tower, out var xform))
        {
            if (tower.State != SensorTowerState.On)
                continue;

            Vector2i? center = null;
            if (tower.RevealRange > 0)
            {
                if (xform.GridUid != ev.Map ||
                    !TryComp(ev.Map, out MapGridComponent? grid) ||
                    !_transform.TryGetGridTilePosition((uid, xform), out var indices, grid))
                {
                    continue;
                }

                center = indices;
            }

            foreach (var from in tower.RevealFrom)
            {
                foreach (var to in tower.RevealTo)
                {
                    ev.Reveals.Add(new TacticalMapReveal(from, to, center, tower.RevealRange));
                }
            }
        }
    }

    private void OnSensorTowerMapInit(Entity<SensorTowerComponent> ent, ref MapInitEvent args)
    {
        UpdateAppearance(ent);
    }

    private void OnSensorTowerInteractUsing(Entity<SensorTowerComponent> ent, ref InteractUsingEvent args)
    {
        var user = args.User;
        if (!_skills.HasSkill(user, ent.Comp.Skill, ent.Comp.SkillLevel))
        {
            var msg = Loc.GetString("rmc-skills-no-training", ("target", ent));
            _popup.PopupClient(msg, ent, user, PopupType.SmallCaution);
            return;
        }

        var used = args.Used;

        if (TryComp<RMCDeviceBreakerComponent>(args.Used, out var breaker) && ent.Comp.State != SensorTowerState.Weld)
        {
            var doafter = new DoAfterArgs(EntityManager, args.User, breaker.DoAfterTime, new RMCDeviceBreakerDoAfterEvent(), args.Used, args.Target, args.Used)
            {
                BreakOnMove = true,
                RequireCanInteract = true,
                BreakOnHandChange = true,
                DuplicateCondition = DuplicateConditions.SameTool
            };

            args.Handled = true;
            _doAfter.TryStartDoAfter(doafter);
            return;
        }

        var correctQuality = ent.Comp.State switch
        {
            SensorTowerState.Weld => ent.Comp.WeldingQuality,
            SensorTowerState.Wire => ent.Comp.CuttingQuality,
            SensorTowerState.Wrench => ent.Comp.WrenchQuality,
            _ => throw new ArgumentOutOfRangeException(),
        };

        args.Handled = true;

        if (_tool.HasQuality(used, correctQuality))
            TryRepair(ent, user, used, ent.Comp.State);
    }

    private void OnSensorTowerInteractHand(Entity<SensorTowerComponent> ent, ref InteractHandEvent args)
    {
        var user = args.User;
        if (HasComp<XenoComponent>(user))
        {
            if (!HasComp<HandsComponent>(user))
                return;

            Destroy(ent, user);
            return;
        }

        if (!_skills.HasSkill(user, ent.Comp.Skill, ent.Comp.SkillLevel))
        {
            _popup.PopupClient(Loc.GetString("rmc-sensor-tower-no-skill"), ent, user, PopupType.SmallCaution);
            return;
        }

        ref var state = ref ent.Comp.State;
        var popup = state switch
        {
            SensorTowerState.Weld => Loc.GetString("rmc-sensor-tower-repair-weld"),
            SensorTowerState.Wire => Loc.GetString("rmc-sensor-tower-repair-wire"),
            SensorTowerState.Wrench => Loc.GetString("rmc-sensor-tower-repair-wrench"),
            SensorTowerState.Off => Loc.GetString("rmc-sensor-tower-turned-on", ("tower", Name(ent))),
            SensorTowerState.On => Loc.GetString("rmc-sensor-tower-turned-off", ("tower", Name(ent))),
            _ => throw new ArgumentOutOfRangeException(),
        };
        _popup.PopupClient(popup, ent, user, PopupType.Medium);

        if (state < SensorTowerState.Off)
            return;

        if (state == SensorTowerState.Off)
        {
            state = SensorTowerState.On;
            ent.Comp.NextBreakAt = _timing.CurTime + ent.Comp.BreakEvery;
        }
        else if (state == SensorTowerState.On)
        {
            state = SensorTowerState.Off;
        }

        Dirty(ent);
        UpdateAppearance(ent);
    }

    private void OnSensorTowerExamined(Entity<SensorTowerComponent> ent, ref ExaminedEvent args)
    {
        if (HasComp<XenoComponent>(args.Examiner))
            return;

        using (args.PushGroup(nameof(SensorTowerComponent)))
        {
            var text = ent.Comp.State switch
            {
                SensorTowerState.Weld => Loc.GetString("rmc-sensor-tower-examine-weld"),
                SensorTowerState.Wire => Loc.GetString("rmc-sensor-tower-examine-wire"),
                SensorTowerState.Wrench => Loc.GetString("rmc-sensor-tower-examine-wrench"),
                SensorTowerState.Off => Loc.GetString("rmc-sensor-tower-examine-offline"),
                SensorTowerState.On => Loc.GetString("rmc-sensor-tower-examine-online"),
                _ => throw new ArgumentOutOfRangeException(),
            };
            args.PushText(text);

            if (ent.Comp.State < SensorTowerState.Off)
            {
                var tool = ent.Comp.State switch
                {
                    SensorTowerState.Wrench => "wrench",
                    SensorTowerState.Wire => "wirecutters",
                    SensorTowerState.Weld => "welder",
                    _ => throw new ArgumentOutOfRangeException(),
                };

                args.PushMarkup(Loc.GetString("rmc-machine-repair-tool-examine", ("tool", tool)));
            }
        }
    }

    private void OnSensorTowerRepairDoAfter(Entity<SensorTowerComponent> ent, ref SensorTowerRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (ent.Comp.State != args.State)
            return;

        ent.Comp.State = args.State switch
        {
            SensorTowerState.Weld => SensorTowerState.Wire,
            SensorTowerState.Wire => SensorTowerState.Wrench,
            SensorTowerState.Wrench => SensorTowerState.Off,
            _ => throw new ArgumentOutOfRangeException(),
        };

        Dirty(ent);
        UpdateAppearance(ent);
    }

    private void OnSensorTowerDestroyDoAfter(Entity<SensorTowerComponent> ent, ref SensorTowerDestroyDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        FullyDestroy(ent);
    }

    public void FullyDestroy(Entity<SensorTowerComponent> ent)
    {
        ent.Comp.State = SensorTowerState.Weld;
        Dirty(ent);
        UpdateAppearance(ent);
    }

    public void SensorTowerIncrementalDestroy(Entity<SensorTowerComponent> ent)
    {
        ent.Comp.State = ent.Comp.State switch
        {
            SensorTowerState.On => SensorTowerState.Wrench,
            SensorTowerState.Off => SensorTowerState.Wrench,
            SensorTowerState.Wrench => SensorTowerState.Wire,
            SensorTowerState.Wire => SensorTowerState.Weld,
            _ => throw new ArgumentOutOfRangeException(),
        };

        Dirty(ent);
        UpdateAppearance(ent);
    }

    private void TryRepair(Entity<SensorTowerComponent> tower, EntityUid user, EntityUid used, SensorTowerState state)
    {
        var quality = state switch
        {
            SensorTowerState.Weld => tower.Comp.WeldingQuality,
            SensorTowerState.Wire => tower.Comp.CuttingQuality,
            SensorTowerState.Wrench => tower.Comp.WrenchQuality,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };

        var delay = state switch
        {
            SensorTowerState.Weld => tower.Comp.WeldingDelay,
            SensorTowerState.Wire => tower.Comp.CuttingDelay,
            SensorTowerState.Wrench => tower.Comp.WrenchDelay,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null)
        };

        _tool.UseTool(
            used,
            user,
            tower,
            (float)delay.TotalSeconds,
            quality,
            new SensorTowerRepairDoAfterEvent(state),
            tower.Comp.WeldingCost
        );
    }

    private void UpdateAppearance(Entity<SensorTowerComponent> tower)
    {
        _appearance.SetData(tower, SensorTowerLayers.Layer, tower.Comp.State);
    }

    private void Destroy(Entity<SensorTowerComponent> tower, EntityUid user)
    {
        if (tower.Comp.State == SensorTowerState.Weld)
        {
            _popup.PopupClient(Loc.GetString("rmc-sensor-tower-xeno-clueless"), user, user, PopupType.SmallCaution);
            return;
        }

        var ev = new SensorTowerDestroyDoAfterEvent();
        var doAfter = new DoAfterArgs(EntityManager, user, tower.Comp.DestroyDelay, ev, tower, tower, user)
        {
            ForceVisible = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
        {
            _popup.PopupClient(Loc.GetString("rmc-sensor-tower-destroy-start", ("tower", Name(tower))), tower, user, PopupType.Medium);
        }
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<SensorTowerComponent>();
        while (query.MoveNext(out var uid, out var tower))
        {
            if (tower.State != SensorTowerState.On)
                continue;

            if (time < tower.NextBreakAt)
                continue;

            tower.NextBreakAt = time + tower.BreakEvery;

            if (!_random.Prob(tower.BreakChance))
            {
                Dirty(uid, tower);
                continue;
            }

            if (_random.Prob(0.75f))
            {
                _popup.PopupEntity(Loc.GetString("rmc-sensor-tower-destroyed-wrench", ("tower", Name(uid))), uid, PopupType.LargeCaution);
                tower.State = SensorTowerState.Wrench;
            }
            else
            {
                _popup.PopupEntity(Loc.GetString("rmc-sensor-tower-destroyed-wire", ("tower", Name(uid))), uid, PopupType.LargeCaution);
                tower.State = SensorTowerState.Wire;
            }

            Dirty(uid, tower);
            UpdateAppearance((uid, tower));
        }
    }
}
