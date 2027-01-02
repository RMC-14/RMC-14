using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.OnCollide;
using Content.Shared._RMC14.Random;
using Content.Shared._RMC14.Xenonids.Despoiler.Catalyze;
using Content.Shared._RMC14.Xenonids.Despoiler.Spray;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Despoiler.OozingWounds;

public sealed partial class XenoDespoilerOozingWoundsSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private XenoDespoilerCatalyzeSystem _despoilerCatalyze = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private MobThresholdSystem _mobThresholds = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedOnCollideSystem _collide = default!;
    [Dependency] private RMCPseudoRandomSystem _rmcPseudoRandom = default!;

    private EntityQuery<XenoDespoilerAcidSprayComponent> _sprayQuery;

    public override void Initialize()
    {
        _sprayQuery = GetEntityQuery<XenoDespoilerAcidSprayComponent>();

        SubscribeLocalEvent<XenoOozingWoundsComponent, XenoDespoilerOozingWoundsActionEvent>(OnUse);
    }

    private void OnUse(Entity<XenoOozingWoundsComponent> ent, ref XenoDespoilerOozingWoundsActionEvent args)
    {
        if (args.Handled)
            return;

        if (!_rmcActions.TryUseAction(args))
            return;

        var empowered = _despoilerCatalyze.TakeEmpowerment(ent.Owner);

        var radius = GetRadius(ent, args);
        var origin = Transform(ent).Coordinates;
        var sprayProto = empowered ? args.AcidSprayEmpoweredProto : args.AcidSprayProto;
        var now = _timing.CurTime;

        var pending = EnsureComp<XenoDespoilerOozingWoundsPendingComponent>(ent);

        foreach (var offset in GetOffsets(radius))
        {
            var cheby = Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y));
            var tile = origin.Offset(offset).SnapToGrid(EntityManager);
            var spawnDelay = args.DistanceDelayPerTile * cheby;

            pending.Pending.Add(new XenoDespoilerOozingWoundsPendingTile
            {
                SpawnAt = now + spawnDelay,
                Tile = GetNetCoordinates(tile),
                SprayProto = sprayProto,
                PuddleProto = args.LingeringAcidProto,
                PuddleChance = args.LingeringAcidChance,
            });
        }

        Dirty(ent, pending);

        if (args.CastSound is { } sound)
            _audio.PlayPredicted(sound, ent, ent);

        args.Handled = true;
    }

    public int GetRadius(EntityUid uid, XenoDespoilerOozingWoundsActionEvent action)
    {
        return action.BaseRadius + ComputeSeverity(uid, action);
    }

    public IEnumerable<Vector2i> GetOffsets(int radius)
    {
        for (var dx = -radius; dx <= radius; dx++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                var euclid = MathF.Sqrt(dx * dx + dy * dy);
                if (euclid > radius + 0.001f)
                    continue;

                yield return new Vector2i(dx, dy);
            }
        }
    }

    private int ComputeSeverity(EntityUid uid, XenoDespoilerOozingWoundsActionEvent action)
    {
        if (!TryComp(uid, out DamageableComponent? dmg))
            return 0;

        if (!_mobThresholds.TryGetIncapThreshold(uid, out var critThreshold) ||
            critThreshold <= 0)
        {
            return 0;
        }

        var hpFrac = 1f - Math.Clamp((float)(dmg.TotalDamage / critThreshold.Value), 0f, 1f);

        var severity = 0;
        if (hpFrac <= action.FirstSeverityHpThreshold)
            severity++;

        if (hpFrac <= action.SecondSeverityHpThreshold)
            severity++;

        return severity;
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<XenoDespoilerOozingWoundsPendingComponent>();
        while (query.MoveNext(out var caster, out var pending))
        {
            var xoroshiro = _rmcPseudoRandom.GetXoroshiro64S(caster);
            pending.Chain ??= _collide.SpawnChain();
            for (var i = pending.Pending.Count - 1; i >= 0; i--)
            {
                var entry = pending.Pending[i];
                if (now < entry.SpawnAt)
                    continue;

                pending.Pending.RemoveAt(i);

                if (TerminatingOrDeleted(caster))
                    continue;

                var coords = GetCoordinates(entry.Tile);
                if (!coords.IsValid(EntityManager))
                    continue;

                var spray = PredictedSpawnAtPosition(entry.SprayProto, coords);
                _hive.SetSameHive(caster, spray);
                var splatter = EnsureComp<XenoAcidSplatterComponent>(spray);
                splatter.Xeno = caster;
                Dirty(spray, splatter);
                _collide.SetChain(spray, pending.Chain.Value);

                if (_sprayQuery.TryComp(spray, out var sprayComp))
                {
                    sprayComp.Caster = caster;
                    Dirty(spray, sprayComp);
                }

                if (!_rmcPseudoRandom.Prob(ref xoroshiro, entry.PuddleChance))
                    continue;

                var puddle = PredictedSpawnAtPosition(entry.PuddleProto, coords);
                _hive.SetSameHive(caster, puddle);
            }

            Dirty(caster, pending);

            if (pending.Pending.Count == 0)
                RemCompDeferred<XenoDespoilerOozingWoundsPendingComponent>(caster);
        }
    }
}
