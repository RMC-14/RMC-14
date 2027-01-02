using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Shared._RMC14.Hallucination;
using Content.Shared._RMC14.Hallucination.Events;
using Content.Shared._RMC14.MotionDetector;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Doors.Components;
using Content.Shared.Humanoid;
using Content.Shared.Popups;
using Content.Shared.Speech.Components;
using Content.Shared.Tag;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects.Components.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._RMC14.Hallucination;

public sealed partial class RMCHallucinationSystem
{
    private static readonly Vector2i[] WeedDirections = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
    private static readonly ProtoId<TagPrototype> SpreaderIgnoreTag = "SpreaderIgnore";

    private readonly HashSet<Entity<DoorComponent>> _doors = new();

    private void InitializeXeno()
    {
        SubscribeLocalEvent<RMCHallucinatingComponent, MotionDetectorScanEvent>(OnMotionDetectorScan);

        SubscribeLocalEvent<RMCHallucinationDoorPryComponent, RMCHallucinateEvent>(OnDoorPry);
        SubscribeLocalEvent<RMCHallucinationFakeChestburstComponent, RMCHallucinateEvent>(OnFakeChestburst);
        SubscribeLocalEvent<RMCHallucinationEdgeLurkerComponent, RMCHallucinateEvent>(OnEdgeLurker);
        SubscribeLocalEvent<RMCHallucinationShadowHandComponent, RMCHallucinateEvent>(OnShadowHand);
        SubscribeNetworkEvent<RMCHallucinationShadowHandGrabEvent>(OnShadowHandGrab);
        SubscribeLocalEvent<RMCHallucinationFakeWeedsComponent, RMCHallucinateEvent>(OnFakeWeeds);

        SubscribeLocalEvent<RMCHallucinationXenoDisguiseComponent, RMCHallucinateEvent>(OnXenoDisguise);
        SubscribeLocalEvent<RMCHallucinationFakeInfectionComponent, RMCHallucinateEvent>(OnFakeInfection);
        SubscribeLocalEvent<RMCHallucinationFakeQueenComponent, RMCHallucinateEvent>(OnFakeQueen);
        SubscribeLocalEvent<RMCHallucinationMotionBlipsComponent, RMCHallucinateEvent>(OnMotionBlips);
        SubscribeLocalEvent<RMCHallucinationXenoSightingComponent, RMCHallucinateEvent>(OnXenoSighting);
        SubscribeLocalEvent<RMCHallucinationFakeParasiteComponent, RMCHallucinateEvent>(OnFakeParasite);
    }

    private void OnXenoDisguise(Entity<RMCHallucinationXenoDisguiseComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeXenoDisguise(ent.Comp, args);
    }

    private void OnFakeInfection(Entity<RMCHallucinationFakeInfectionComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeInfection(args.Victim, ent);
    }

    private void OnFakeQueen(Entity<RMCHallucinationFakeQueenComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeQueen(args.Victim, ent);
    }

    private void OnMotionBlips(Entity<RMCHallucinationMotionBlipsComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeMotionBlips(args.Victim, ent);
    }

    private void OnXenoSighting(Entity<RMCHallucinationXenoSightingComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeXenoSighting(args.Victim, ent.Comp);
    }

    private void OnFakeParasite(Entity<RMCHallucinationFakeParasiteComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeParasite(args.Victim, ent);
    }

    private void OnDoorPry(Entity<RMCHallucinationDoorPryComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeDoorPry(args.Victim, ent.Comp);
    }

    private void OnFakeChestburst(Entity<RMCHallucinationFakeChestburstComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeChestburst(args.Victim, ent.Comp);
    }

    private void OnEdgeLurker(Entity<RMCHallucinationEdgeLurkerComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeEdgeLurker(ent.Comp, args);
    }

    private void OnFakeWeeds(Entity<RMCHallucinationFakeWeedsComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeWeeds(ent.Comp, args);
    }

    private bool FakeDoorPry(Entity<RMCHallucinatingComponent> ent, RMCHallucinationDoorPryComponent settings)
    {
        var victim = _transform.GetMapCoordinates(ent);
        _candidates.Clear();
        _doors.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ViewRange, _doors);
        foreach (var door in _doors)
        {
            if (door.Comp.State != DoorState.Closed ||
                (_transform.GetMapCoordinates(door).Position - victim.Position).Length() < settings.MinDistance)
            {
                continue;
            }

            _candidates.Add(door);
        }

        if (_candidates.Count == 0)
            return false;

        var coords = Transform(_random.Pick(_candidates)).Coordinates;
        AddStep(ent, TimeSpan.Zero, new RMCHallucinationStep { Coordinates = coords, Sound = settings.PrySound });
        AddStep(ent, RandomTime(settings.SecondPryMin, settings.SecondPryMax), new RMCHallucinationStep { Coordinates = coords, Sound = settings.PrySound });
        AddStep(ent, RandomTime(settings.HissMin, settings.HissMax), new RMCHallucinationStep { Coordinates = coords, Sound = settings.HissSound });
        return true;
    }

    private bool FakeChestburst(Entity<RMCHallucinatingComponent> ent, RMCHallucinationFakeChestburstComponent settings)
    {
        var screamer = ent.Owner;
        _candidates.Clear();
        _humanoids.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, settings.ScreamerRange, _humanoids);
        foreach (var humanoid in _humanoids)
        {
            if (humanoid.Owner != ent.Owner && HasComp<VocalComponent>(humanoid))
                _candidates.Add(humanoid);
        }

        if (_candidates.Count > 0)
            screamer = _random.Pick(_candidates);

        var coords = OffsetFromVictim(ent, settings.DistanceMin, settings.DistanceMax);
        if (TryComp(screamer, out VocalComponent? vocal) &&
            vocal.EmoteSounds is { } soundsId &&
            _prototypes.TryIndex(soundsId, out var sounds) &&
            (sounds.Sounds.GetValueOrDefault(settings.ScreamEmote) ?? sounds.FallbackSound) is { } scream)
        {
            AddStep(ent, TimeSpan.Zero, new RMCHallucinationStep { Coordinates = coords, Sound = scream });
        }

        AddStep(ent, RandomTime(settings.BurstMin, settings.BurstMax), new RMCHallucinationStep { Coordinates = coords, Sound = settings.BurstSound });
        return true;
    }

    private void OnShadowHand(Entity<RMCHallucinationShadowHandComponent> ent, ref RMCHallucinateEvent args)
    {
        if (OnCooldown(args) || Prototype(ent) is not { } prototype)
            return;

        var settings = ent.Comp;
        StartCooldown(args, settings.Cooldown);
        args.Victim.Comp.ShadowHand = ent;
        args.Victim.Comp.ShadowHandYankUntil = _timing.CurTime + settings.StaggerMax + settings.EyesLead + settings.Lifetime + settings.YankGrace;
        SendToVictim(args.Victim, new RMCHallucinationShadowHandEvent(prototype.ID));
        args.Handled = true;
    }

    private void OnShadowHandGrab(RMCHallucinationShadowHandGrabEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } victim ||
            !TryComp(victim, out RMCHallucinatingComponent? hallucinating) ||
            hallucinating.ShadowHandYankUntil is not { } until ||
            _timing.CurTime >= until ||
            !TryComp(hallucinating.ShadowHand, out RMCHallucinationShadowHandComponent? settings))
        {
            return;
        }

        hallucinating.ShadowHand = null;
        hallucinating.ShadowHandYankUntil = null;

        _lightOut.TurnOffLights(victim);

        if (_hands.GetActiveItem(victim) is not { } item ||
            !_hands.TryDrop(victim, item, checkActionBlocker: false))
        {
            return;
        }

        var direction = msg.Direction;
        if (float.IsFinite(direction.X) && float.IsFinite(direction.Y) && direction.LengthSquared() > 0.0001f)
        {
            _throwing.TryThrow(item,
                Vector2.Normalize(direction) * settings.YankDistance,
                settings.YankSpeed,
                recoil: false,
                playSound: false);
        }

        _popup.PopupEntity(string.Format(settings.YankMessage, Name(item)), victim, victim, PopupType.MediumCaution);
    }

    private bool FakeEdgeLurker(RMCHallucinationEdgeLurkerComponent settings, in RMCHallucinateEvent args)
    {
        var ent = args.Victim;
        if (OnCooldown(args) || !TryPickFloorInView(ent, out var coords, ViewRange - settings.EdgeMargin))
            return false;

        StartCooldown(args, settings.Duration);
        SendToVictim(ent, new RMCHallucinationLurkerEvent(
            settings.Visual,
            GetNetCoordinates(coords),
            settings.Duration,
            settings.VanishRange,
            settings.HoverRange,
            settings.Fade));
        return true;
    }

    private bool FakeWeeds(RMCHallucinationFakeWeedsComponent settings, in RMCHallucinateEvent args)
    {
        var ent = args.Victim;
        if (OnCooldown(args) ||
            !_prototypes.TryIndex(settings.NodePrototype, out var nodePrototype) ||
            !nodePrototype.TryGetComponent(out XenoWeedsComponent? nodeWeeds, _compFactory) ||
            !_prototypes.TryIndex(settings.WeedsPrototype, out var weedsPrototype) ||
            !weedsPrototype.TryGetComponent(out XenoWeedsSpreadingComponent? spreading, _compFactory) ||
            !TryPickFloorInView(ent, out var origin, settings.MinDistance) ||
            !TryComp(origin.EntityId, out MapGridComponent? gridComp))
        {
            return false;
        }

        var grid = new Entity<MapGridComponent>(origin.EntityId, gridComp);
        var node = _map.TileIndicesFor(grid, gridComp, origin);
        if (!CanFakeWeedsGrow(grid, node))
            return false;

        var range = nodeWeeds.Range;
        var steps = new Dictionary<Vector2i, int> { [node] = 0 };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(node);

        var tiles = new List<Vector2i>();
        var tileSteps = new List<int>();
        var lastStep = 0;
        while (queue.TryDequeue(out var tile))
        {
            var step = steps[tile];
            tiles.Add(tile);
            tileSteps.Add(step);
            lastStep = Math.Max(lastStep, step);

            foreach (var dir in WeedDirections)
            {
                var next = tile + dir;
                var diff = next - node;
                if (steps.ContainsKey(next) ||
                    Math.Abs(diff.X) >= range ||
                    Math.Abs(diff.Y) >= range ||
                    !CanFakeWeedsGrow(grid, next))
                {
                    continue;
                }

                steps[next] = step + 1;
                queue.Enqueue(next);
            }
        }

        var fadeAt = spreading.SpreadDelay * lastStep + settings.Linger;
        StartCooldown(args, fadeAt + settings.Fade);

        _audio.PlayStatic(settings.PlantSound, ent, origin);
        SendToVictim(ent, new RMCHallucinationWeedsEvent(settings.WeedsPrototype, GetNetEntity(grid), node, tiles, tileSteps, spreading.SpreadDelay, fadeAt, settings.Fade));
        return true;
    }

    private bool CanFakeWeedsGrow(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) ||
            tileRef.Tile.IsEmpty ||
            _turf.IsSpace(tileRef) ||
            !_xenoWeeds.CanSpreadWeedsPopup(grid, tile, null, null))
        {
            return false;
        }

        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<XenoWeedsComponent>(uid))
                return false;

            if (TryComp(uid, out AirtightComponent? airtight) &&
                airtight.AirBlocked &&
                !_tag.HasTag(uid.Value, SpreaderIgnoreTag) &&
                !HasComp<AllowWeedSpreadComponent>(uid))
            {
                return false;
            }
        }

        return true;
    }

    private bool FakeXenoDisguise(RMCHallucinationXenoDisguiseComponent settings, in RMCHallucinateEvent args)
    {
        var ent = args.Victim;
        if (OnCooldown(args) || settings.Xenos.Count == 0)
            return false;

        _candidates.Clear();
        _humanoids.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ViewRange, _humanoids);
        foreach (var humanoid in _humanoids)
        {
            if (humanoid.Owner == ent.Owner ||
                !_mobState.IsAlive(humanoid) ||
                !_examine.InRangeUnOccluded(ent, humanoid, ViewRange + 1))
            {
                continue;
            }

            _candidates.Add(humanoid);
        }

        if (_candidates.Count == 0)
            return false;

        StartCooldown(args, settings.Duration);
        SendToVictim(ent, new RMCHallucinationDisguiseEvent(GetNetEntity(_random.Pick(_candidates)), _random.Pick(settings.Xenos), settings.Duration));
        return true;
    }

    private bool FakeInfection(Entity<RMCHallucinatingComponent> ent, Entity<RMCHallucinationFakeInfectionComponent> settings)
    {
        if (ent.Comp.Infection != null || HasComp<VictimInfectedComponent>(ent))
            return false;

        var time = _timing.CurTime;
        ent.Comp.Infection = new RMCHallucinationInfection
        {
            Event = settings,
            Start = time,
            End = time + settings.Comp.Duration,
            NextSymptom = time + RandomTime(settings.Comp.FirstSymptomMin, settings.Comp.FirstSymptomMax),
        };

        return true;
    }

    private void UpdateFakeInfection(Entity<RMCHallucinatingComponent> ent)
    {
        var time = _timing.CurTime;
        if (ent.Comp.Infection is not { } infection || time < infection.NextSymptom)
            return;

        if (!TryComp(infection.Event, out RMCHallucinationFakeInfectionComponent? settings))
        {
            ent.Comp.Infection = null;
            return;
        }

        if (time >= infection.End)
        {
            ent.Comp.Infection = null;
            _popup.PopupEntity(Loc.GetString(settings.BurstMessage), ent, ent, PopupType.MediumCaution);
            return;
        }

        infection.NextSymptom = time + RandomTime(settings.SymptomMin, settings.SymptomMax);
        if (settings.Stages.Count == 0)
            return;

        var progress = (float) ((time - infection.Start) / (infection.End - infection.Start));
        var stage = settings.Stages[^1];
        foreach (var candidate in settings.Stages)
        {
            if (progress < candidate.Until)
            {
                stage = candidate;
                break;
            }
        }

        if (stage.Messages.Count == 0)
            return;

        _popup.PopupEntity(Loc.GetString(_random.Pick(stage.Messages)), ent, ent, stage.Popup);
    }

    private bool FakeQueen(Entity<RMCHallucinatingComponent> ent, Entity<RMCHallucinationFakeQueenComponent> settings)
    {
        if (ent.Comp.Queen != null ||
            Transform(ent).GridUid is not { } grid ||
            !TryGetLocalPosition(ent, grid, out var victim))
        {
            return false;
        }

        ent.Comp.Queen = new RMCHallucinationQueen
        {
            Event = settings,
            Grid = grid,
            Position = victim + _random.NextAngle().ToVec() * settings.Comp.StartDistance,
            StepsLeft = (int) settings.Comp.StartDistance * 2,
            NextStep = _timing.CurTime,
        };

        return true;
    }

    private void UpdateFakeQueen(Entity<RMCHallucinatingComponent> ent)
    {
        if (ent.Comp.Queen is not { } queen || _timing.CurTime < queen.NextStep)
            return;

        if (queen.StepsLeft <= 0 ||
            !TryComp(queen.Event, out RMCHallucinationFakeQueenComponent? settings) ||
            !TryGetLocalPosition(ent, queen.Grid, out var victim))
        {
            ent.Comp.Queen = null;
            return;
        }

        if (Vector2.Distance(queen.Position, victim) <= settings.ArriveDistance)
        {
            _audio.PlayStatic(settings.GrowlSound, ent, new EntityCoordinates(queen.Grid, queen.Position));
            ent.Comp.Queen = null;
            return;
        }

        queen.StepsLeft--;
        queen.NextStep += settings.StepEvery;
        queen.Position += Vector2.Normalize(victim - queen.Position);
        _audio.PlayStatic(settings.StepSound, ent, new EntityCoordinates(queen.Grid, queen.Position));
    }

    private bool FakeMotionBlips(Entity<RMCHallucinatingComponent> ent, Entity<RMCHallucinationMotionBlipsComponent> settings)
    {
        if (ent.Comp.Blips != null || !IsUsingMotionDetector(ent))
            return false;

        var blips = new RMCHallucinationBlips
        {
            Event = settings,
            End = _timing.CurTime + RandomTime(settings.Comp.DurationMin, settings.Comp.DurationMax),
        };

        var count = _random.Next(settings.Comp.CountMin, settings.Comp.CountMax + 1);
        for (var i = 0; i < count; i++)
        {
            blips.Offsets.Add(_random.NextAngle().ToVec() * _random.NextFloat(settings.Comp.DistanceMin, settings.Comp.DistanceMax));
        }

        ent.Comp.Blips = blips;
        return true;
    }

    private void UpdateFakeBlips(Entity<RMCHallucinatingComponent> ent)
    {
        if (ent.Comp.Blips is { } blips && _timing.CurTime >= blips.End)
            ent.Comp.Blips = null;
    }

    private bool IsUsingMotionDetector(EntityUid uid)
    {
        var query = EntityQueryEnumerator<MotionDetectorComponent>();
        while (query.MoveNext(out var detector))
        {
            if (detector.Enabled && detector.LastUser == uid)
                return true;
        }

        return false;
    }

    private void OnMotionDetectorScan(Entity<RMCHallucinatingComponent> ent, ref MotionDetectorScanEvent args)
    {
        if (ent.Comp.Blips is not { } blips ||
            _timing.CurTime >= blips.End ||
            !TryComp(blips.Event, out RMCHallucinationMotionBlipsComponent? settings))
        {
            return;
        }

        var center = _transform.GetMapCoordinates(ent);
        for (var i = 0; i < blips.Offsets.Count; i++)
        {
            var offset = blips.Offsets[i];
            if (offset.Length() > args.Range)
                offset = Vector2.Normalize(offset) * args.Range;

            args.Blips.Add(new Blip(new MapCoordinates(center.Position + offset, center.MapId), false));

            if (offset.Length() > settings.Step + 1)
                offset -= Vector2.Normalize(offset) * settings.Step;

            blips.Offsets[i] = offset;
        }
    }

    private bool FakeXenoSighting(Entity<RMCHallucinatingComponent> ent, RMCHallucinationXenoSightingComponent settings)
    {
        if (settings.Xenos.Count == 0 ||
            Transform(ent).GridUid is not { } grid ||
            !TryComp(grid, out MapGridComponent? gridComp) ||
            !TryGetLocalPosition(ent, grid, out var victim) ||
            !TryPickFloorInView(ent, out var start, settings.MinDistance))
        {
            return false;
        }

        var away = start.Position - victim;
        var side = new Vector2(-away.Y, away.X);
        if (_random.Prob(0.5f))
            side = -side;

        side = Vector2.Normalize(side);
        var end = start.Position;
        var length = 0;
        while (length < settings.MaxTiles && !IsBlocked((grid, gridComp), end, side))
        {
            end += side;
            length++;
        }

        var xeno = _random.Pick(settings.Xenos);
        if (length < settings.MinTiles || xeno.Speed <= 0)
            return false;

        var travel = TimeSpan.FromSeconds(length / xeno.Speed);
        SendToVictim(ent, new RMCHallucinationMovingVisualEvent(
            xeno.Prototype,
            null,
            GetNetCoordinates(start),
            GetNetCoordinates(new EntityCoordinates(grid, end)),
            TimeSpan.Zero,
            travel,
            TimeSpan.Zero));

        return true;
    }

    private bool FakeParasite(Entity<RMCHallucinatingComponent> ent, Entity<RMCHallucinationFakeParasiteComponent> settings)
    {
        if (ent.Comp.Parasite != null ||
            Transform(ent).GridUid is not { } grid ||
            !TryPickFloorInView(ent, out var start, settings.Comp.LeapRange + 2))
        {
            return false;
        }

        var comp = settings.Comp;
        ent.Comp.Parasite = new RMCHallucinationParasite
        {
            Event = settings,
            Grid = grid,
            Chase = new RMCHallucinationParasiteChase(start.Position, comp.RunSpeed, comp.LeapRange, comp.LeapDelay, comp.LeapTime, _timing.CurTime + comp.GiveUp),
        };

        _audio.PlayStatic(comp.SkitterSound, ent, start);
        SendToVictim(ent, new RMCHallucinationParasiteEvent(
            comp.Visual,
            GetNetCoordinates(start),
            comp.RunSpeed,
            comp.LeapRange,
            comp.LeapDelay,
            comp.LeapTime,
            comp.GiveUp));

        return true;
    }

    private void UpdateFakeParasite(Entity<RMCHallucinatingComponent> ent, float frameTime)
    {
        if (ent.Comp.Parasite is not { } parasite)
            return;

        var time = _timing.CurTime;
        if (time >= parasite.Chase.GiveUpAt ||
            !TryComp(parasite.Event, out RMCHallucinationFakeParasiteComponent? settings) ||
            !TryGetLocalPosition(ent, parasite.Grid, out var victim))
        {
            EndFakeParasite(ent);
            return;
        }

        if (!parasite.Chase.Update(victim, time, frameTime))
            return;

        EndFakeParasite(ent);
        if (_mobState.IsIncapacitated(ent))
            return;

        _stun.TryStun(ent, settings.Knockdown, true);
        _stun.TryKnockdown(ent, settings.Knockdown, true);
        _popup.PopupEntity("The parasite leaps onto your face!", ent, ent, PopupType.LargeCaution);
        var possessive = CompOrNull<GrammarComponent>(ent)?.Gender switch
        {
            Gender.Male => "his",
            Gender.Female => "her",
            Gender.Neuter => "its",
            _ => "their",
        };
        PopupOthers(ent, name => $"{name} collapses, clawing at {possessive} face!", PopupType.MediumCaution);

        if (TryComp(ent, out InfectableComponent? infectable) &&
            TryComp(ent, out HumanoidAppearanceComponent? appearance) &&
            infectable.Sound.TryGetValue(appearance.Sex, out var sound))
        {
            _audio.PlayGlobal(sound, ent);
        }

        SendToVictim(ent, new RMCHallucinationFaceEvent(settings.FaceVisual, settings.FaceDuration, settings.FaceFade));
    }

    private void EndFakeParasite(Entity<RMCHallucinatingComponent> ent)
    {
        ent.Comp.Parasite = null;
        SendToVictim(ent, new RMCHallucinationParasiteEndEvent());
    }
}
