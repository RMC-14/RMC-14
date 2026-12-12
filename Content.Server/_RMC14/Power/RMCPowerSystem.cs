using System.Runtime.InteropServices;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Materials;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.PowerCell;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Power;
using Content.Shared.Audio;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.PowerCell;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Power;

public sealed partial class RMCPowerSystem : SharedRMCPowerSystem
{
    [Dependency] private SharedAmbientSoundSystem _ambientSound = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private PowerCellSystem _cell = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MaterialStorageSystem _materialStorage = default!;
    [Dependency] private RMCPortableGeneratorSystem _portableGenerator = default!;

    [ViewVariables]
    private TimeSpan _nextUpdate;

    [ViewVariables]
    private TimeSpan _updateEvery;

    [ViewVariables]
    private float _powerLoadMultiplier;

    private EntityQuery<RMCApcComponent> _apcQuery;
    private EntityQuery<AppearanceComponent> _appearanceQuery;
    private EntityQuery<RMCAreaPowerComponent> _areaPowerQuery;
    private EntityQuery<BatteryComponent> _batteryQuery;

    private readonly Dictionary<EntityUid, List<(Entity<RMCApcComponent, TransformComponent> Apc, Entity<BatteryComponent>? Cell)>> _apcs = new();
    private readonly Dictionary<EntityUid, float> _portableGenPower = new();
    private readonly List<EntityUid> _toRemove = new();

    public override void Initialize()
    {
        base.Initialize();

        _apcQuery = GetEntityQuery<RMCApcComponent>();
        _appearanceQuery = GetEntityQuery<AppearanceComponent>();
        _areaPowerQuery = GetEntityQuery<RMCAreaPowerComponent>();
        _batteryQuery = GetEntityQuery<BatteryComponent>();

        SubscribeLocalEvent<RMCPowerReceiverComponent, PowerChangedEvent>(OnReceiverPowerChanged);
        SubscribeLocalEvent<ActiveChargerComponent, ComponentInit>(OnActiveChargerInit);
        SubscribeLocalEvent<ActiveChargerComponent, ComponentShutdown>(OnActiveChargerShutdown);
        SubscribeLocalEvent<RMCPowerUsageDisplayComponent, ExaminedEvent>(OnUsageDisplayEvent);
        SubscribeLocalEvent<RMCPortableGeneratorComponent,RMCGeneratorEmpty>(OnGeneratorEmpty);

        Subs.CVar(_config, RMCCVars.RMCPowerUpdateEverySeconds, v => _updateEvery = TimeSpan.FromSeconds(v), true);
        Subs.CVar(_config, RMCCVars.RMCPowerLoadMultiplier, v => _powerLoadMultiplier = v, true);
    }

    private void OnUsageDisplayEvent(Entity<RMCPowerUsageDisplayComponent> ent, ref ExaminedEvent args)
    {
        if (!_cell.TryGetBatteryFromSlot(ent, out var battery) || !TryComp<PowerCellDrawComponent>(ent, out var draw))
            return;

        var maxUses = (int)(battery.MaxCharge / draw.UseRate);
        var uses = (int)(battery.CurrentCharge / draw.UseRate);

        args.PushMarkup(Loc.GetString(ent.Comp.PowerText, ("uses", uses), ("maxuses", maxUses)));
    }

    private void OnReceiverPowerChanged(Entity<RMCPowerReceiverComponent> ent, ref PowerChangedEvent args)
    {
        ent.Comp.Mode = args.Powered ? ent.Comp.RequestedMode : RMCPowerMode.Off;
        Dirty(ent);
        ToUpdate.Add(ent);
    }

    private void OnActiveChargerInit(Entity<ActiveChargerComponent> ent, ref ComponentInit args)
    {
        SetChargerPowerMode(ent.Owner, true);
    }

    private void OnActiveChargerShutdown(Entity<ActiveChargerComponent> ent, ref ComponentShutdown args)
    {
        SetChargerPowerMode(ent.Owner, false);
    }

    private void SetChargerPowerMode(EntityUid uid, bool charging)
    {
        if (!HasComp<ChargerComponent>(uid) || !HasComp<RMCPowerReceiverComponent>(uid))
        {
            return;
        }

        SetReceiverMode(uid, charging ? RMCPowerMode.Active : RMCPowerMode.Idle);
    }

    protected override void OnReceiverMapInit(Entity<RMCPowerReceiverComponent> ent, ref MapInitEvent args)
    {
        base.OnReceiverMapInit(ent, ref args);

        if (!TryComp(ent, out ApcPowerReceiverComponent? receiver))
            return;

        if (receiver.NeedsPower)
            return;

        receiver.Powered = true;

        Dirty(ent, ent.Comp);

        var ev = new PowerChangedEvent(true, 0);
        RaiseLocalEvent(ent, ref ev);

        if (_appearanceQuery.TryComp(ent, out var appearance))
            _appearance.SetData(ent, PowerDeviceVisuals.Powered, true, appearance);
    }

    protected override void PowerUpdated(Entity<RMCAreaPowerComponent> area, RMCPowerChannel channel, bool on)
    {
        base.PowerUpdated(area, channel, on);

        var receivers = GetAreaReceivers(area, channel);
        var ev = new PowerChangedEvent(on, 0);
        foreach (var receiver in receivers)
        {
            UpdateReceiverPower(receiver, ref ev);
        }
    }

    public override bool IsPowered(EntityUid ent)
    {
        return TryComp(ent, out ApcPowerReceiverComponent? receiver) && receiver.Powered;
    }

    private void OnGeneratorEmpty(Entity<RMCPortableGeneratorComponent> ent, ref RMCGeneratorEmpty args)
    {
        _materialStorage.EjectAllMaterial(ent);
        Dirty(ent);
    }

    private void UpdatePortableGenerators()
    {
        _portableGenPower.Clear();

        var portableGens = EntityQueryEnumerator<RMCPortableGeneratorComponent, TransformComponent>();
        while (portableGens.MoveNext(out var uid, out var gen, out var xform))
        {
            if (!gen.On)
            {
                if (gen.Heat > 0)
                {
                    gen.Heat = Math.Max(gen.Heat - 2f, 0f);
                    Dirty(uid, gen);
                }

                continue;
            }

            if (!xform.Anchored)
            {
                _portableGenerator.StopPortableGenerator((uid, gen));
                continue;
            }

            if (_materialStorage.GetMaterialAmount(uid, gen.Material) <= 0 && gen.FractionalMaterial <= 0f)
            {
                _portableGenerator.StopPortableGenerator((uid, gen));
                continue;
            }

            var setting = gen.PowerGenPercent / 100f;
            var consumeThisFrame = (gen.MaterialPerSheet / gen.TimePerSheet) * (float)_updateEvery.TotalSeconds * setting;
            gen.FractionalMaterial -= consumeThisFrame;

            if (gen.FractionalMaterial < 0f)
            {
                var consumeWhole = Math.Min(
                    -(int)MathF.Floor(gen.FractionalMaterial),
                    _materialStorage.GetMaterialAmount(uid, gen.Material));

                if (consumeWhole > 0 && !_materialStorage.TryChangeMaterialAmount(uid, gen.Material, -consumeWhole))
                {
                    gen.FractionalMaterial = 0f;
                    _portableGenerator.StopPortableGenerator((uid, gen));
                    continue;
                }

                gen.FractionalMaterial += consumeWhole;
            }

            var lowerLimit = 56f + setting * 10f;
            var upperLimit = 76f + setting * 10f;
            var bias = 0f;

            if (setting > 4)
            {
                upperLimit = 400f;
                bias = setting * 3;
            }

            if (gen.Heat < lowerLimit)
            {
                gen.Heat += 3f;
            }
            else
            {
                gen.Heat += _random.NextFloat(-7 + bias, 8 + bias);

                if (gen.Heat < lowerLimit)
                    gen.Heat = lowerLimit;

                if (gen.Heat > upperLimit)
                    gen.Heat = upperLimit;
            }

            // This can't ever happen under normal gameplay circumstances
            if (gen.Heat > gen.OverheatThreshold)
            {
                _explosion.QueueExplosion(
                    uid,
                    ExplosionSystem.DefaultExplosionPrototypeId,
                    gen.ExplosionIntensity,
                    gen.ExplosionSlope,
                    gen.ExplosionMaxIntensity);

                QueueDel(uid);
                continue;
            }

            if (_area.TryGetArea(uid, out var areaEnt, out _) &&
                _areaPowerQuery.TryComp(areaEnt.Value, out _))
            {
                ref var areaPower = ref CollectionsMarshal.GetValueRefOrAddDefault(_portableGenPower, areaEnt.Value, out _);
                areaPower += gen.Watts * setting;
            }

            _ambientSound.SetAmbience(uid, true);
            Dirty(uid, gen);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_nextUpdate > _timing.CurTime)
            return;

        _nextUpdate = _timing.CurTime + _updateEvery;
        UpdateOverloadedReactorFeedback(_timing.CurTime);

        _toRemove.Clear();
        foreach (var (map, apcs) in _apcs)
        {
            if (TerminatingOrDeleted(map))
                _toRemove.Add(map);

            apcs.Clear();
        }

        foreach (var remove in _toRemove)
        {
            _apcs.Remove(remove);
        }

        _toRemove.Clear();

        UpdatePortableGenerators();

        var power = new Dictionary<EntityUid, float>();
        var generators = EntityQueryEnumerator<RMCFusionReactorComponent, TransformComponent>();
        while (generators.MoveNext(out var generator, out var xform))
        {
            if (generator.State != RMCFusionReactorState.Working ||
                xform.MapUid is not { } map)
            {
                continue;
            }

            ref var mapPower = ref CollectionsMarshal.GetValueRefOrAddDefault(power, map, out _);
            mapPower += generator.Watts;
        }

        var areas = EntityQueryEnumerator<RMCAreaPowerComponent>();
        while (areas.MoveNext(out var uid, out var areaPower))
        {
            foreach (var apc in areaPower.Apcs)
            {
                if (TerminatingOrDeleted(apc) ||
                    !TryComp(apc, out TransformComponent? xform))
                {
                    _toRemove.Add(apc);
                    continue;
                }

                if (xform.MapUid is not { } map)
                    continue;

                if (!_apcQuery.TryComp(apc, out var apcComp))
                    continue;

                Entity<BatteryComponent>? cell = null;
                if (_container.TryGetContainer(apc, apcComp.CellContainerSlot, out var container) &&
                    container.ContainedEntities.TryFirstOrNull(out var cellId) &&
                    _batteryQuery.TryComp(cellId, out var battery))
                {
                    cell = (cellId.Value, battery);
                }

                _apcs.GetOrNew(map).Add(((apc, apcComp, xform), cell));
            }

            foreach (var remove in _toRemove)
            {
                areaPower.Apcs.Remove(remove);
            }

            if (_toRemove.Count > 0)
                Dirty(uid, areaPower);

            _toRemove.Clear();
        }

        foreach (var (map, apcList) in _apcs)
        {
            var wattsPer = 0f;
            if (power.TryGetValue(map, out var watts))
                wattsPer = watts / apcList.Count;

            var apcs = CollectionsMarshal.AsSpan(apcList);
            foreach (ref var tuple in apcs)
            {
                ref var apc = ref tuple.Apc;
                ref var cell = ref tuple.Cell;
                var apcComp = apc.Comp1;
                if (cell == null)
                {
                    apcComp.ExternalPower = false;
                    apcComp.ChargeStatus = RMCApcChargeStatus.NotCharging;
                    var channels = apcComp.Channels.AsSpan();
                    foreach (ref var channel in channels)
                    {
                        channel.Watts = 0;
                    }

                    Dirty(apc, apcComp);
                }

                if (!_areaPowerQuery.TryComp(apcComp.Area, out var areaComp))
                    continue;

                var area = new Entity<RMCAreaPowerComponent>(apcComp.Area.Value, areaComp);
                if (apcComp.Broken)
                {
                    UpdateApcChannel(apc, area, RMCPowerChannel.Equipment, false);
                    UpdateApcChannel(apc, area, RMCPowerChannel.Lighting, false);
                    UpdateApcChannel(apc, area, RMCPowerChannel.Environment, false);
                    _light.SetEnabled(apc, false);
                    continue;
                }

                var loadSpan = area.Comp.Load.AsSpan();
                var totalLoad = 0;
                for (var i = 0; i < loadSpan.Length; i++)
                {
                    var load = (int) (loadSpan[i] * _powerLoadMultiplier);
                    totalLoad += load;
                    apcComp.Channels[i].Watts = load;
                }

                totalLoad += area.Comp.OneOffLoad;
                if (area.Comp.OneOffLoad != 0)
                {
                    area.Comp.OneOffLoad = 0;
                    Dirty(area);
                }

                var effectiveWattsPer = wattsPer;
                if (_portableGenPower.TryGetValue(apcComp.Area.Value, out var genWatts))
                {
                    var apcCountInArea = area.Comp.Apcs.Count;
                    if (apcCountInArea > 0)
                        effectiveWattsPer += genWatts / apcCountInArea;
                }

                if (cell == null)
                {
                    apcComp.ChargePercentage = 0;
                }
                else
                {
                    var batteryEnt = new Entity<BatteryComponent>(cell.Value, cell.Value.Comp);
                    var drawn = effectiveWattsPer;
                    drawn -= totalLoad;
                    if (drawn <= 0)
                    {
                        apcComp.ChargeStatus = RMCApcChargeStatus.NotCharging;
                        _battery.UseCharge(batteryEnt, -drawn, batteryEnt);
                    }
                    else
                    {
                        _battery.SetCharge(batteryEnt, batteryEnt.Comp.CurrentCharge + drawn, batteryEnt);

                        apcComp.ChargeStatus = _battery.IsFull(batteryEnt, batteryEnt)
                            ? RMCApcChargeStatus.FullCharge
                            : RMCApcChargeStatus.Charging;
                    }

                    apcComp.ChargePercentage = batteryEnt.Comp.CurrentCharge / batteryEnt.Comp.MaxCharge;
                }

                switch (apcComp.ChargePercentage)
                {
                    case > 0.33f:
                        UpdateApcChannel(apc, area, RMCPowerChannel.Equipment, true);
                        UpdateApcChannel(apc, area, RMCPowerChannel.Lighting, true);
                        UpdateApcChannel(apc, area, RMCPowerChannel.Environment, true);
                        break;
                    case > 0.16f:
                        UpdateApcChannel(apc, area, RMCPowerChannel.Equipment, false);
                        UpdateApcChannel(apc, area, RMCPowerChannel.Lighting, true);
                        UpdateApcChannel(apc, area, RMCPowerChannel.Environment, true);
                        break;
                    case > 0.01f:
                        UpdateApcChannel(apc, area, RMCPowerChannel.Equipment, false);
                        UpdateApcChannel(apc, area, RMCPowerChannel.Lighting, false);
                        UpdateApcChannel(apc, area, RMCPowerChannel.Environment, true);
                        break;
                    default:
                        UpdateApcChannel(apc, area, RMCPowerChannel.Equipment, false);
                        UpdateApcChannel(apc, area, RMCPowerChannel.Lighting, false);
                        UpdateApcChannel(apc, area, RMCPowerChannel.Environment, false);
                        break;
                }

                _appearance.SetData(apc, RMCApcVisualsLayers.Power, apcComp.ChargeStatus);
                _light.SetEnabled(apc, true);
                _light.SetColor(apc,
                    apcComp.ChargeStatus switch
                    {
                        RMCApcChargeStatus.FullCharge => Color.FromHex("#64C864"),
                        RMCApcChargeStatus.Charging => Color.FromHex("#6496FA"),
                        RMCApcChargeStatus.NotCharging => Color.FromHex("#ff3b3b"),
                        _ => Color.White,
                    });

                Dirty(apc, apcComp);
            }
        }
    }

    private void UpdateOverloadedReactorFeedback(TimeSpan time)
    {
        var reactors = EntityQueryEnumerator<RMCFusionReactorComponent, TransformComponent>();
        while (reactors.MoveNext(out var uid, out var reactor, out var xform))
        {
            if (!reactor.Overloaded)
            {
                reactor.OverloadNextFeedbackAt = TimeSpan.Zero;
                continue;
            }

            if (reactor.State != RMCFusionReactorState.Working || xform.MapUid == null)
                continue;

            if (reactor.OverloadNextFeedbackAt == TimeSpan.Zero)
            {
                reactor.OverloadNextFeedbackAt = time + GetOverloadFeedbackDelay(reactor);
                continue;
            }

            if (time < reactor.OverloadNextFeedbackAt)
                continue;

            reactor.OverloadNextFeedbackAt = time + GetOverloadFeedbackDelay(reactor);

            var hiss = _random.Prob(0.4f);
            _popup.PopupEntity(
                Loc.GetString(hiss
                    ? "rmc-fusion-reactor-overload-feedback-hiss"
                    : "rmc-fusion-reactor-overload-feedback-hum",
                    ("reactor", uid)),
                uid,
                PopupType.SmallCaution);
            _audio.PlayPvs(hiss ? reactor.OverloadHissSound : reactor.OverloadHumSound, uid);
        }
    }

    private TimeSpan GetOverloadFeedbackDelay(RMCFusionReactorComponent reactor)
    {
        var min = Math.Max(0, reactor.OverloadFeedbackMinDelay.TotalSeconds);
        var max = Math.Max(min, reactor.OverloadFeedbackMaxDelay.TotalSeconds);
        if (max <= min)
            return TimeSpan.FromSeconds(min);

        return TimeSpan.FromSeconds(_random.NextFloat((float) min, (float) max));
    }
}
