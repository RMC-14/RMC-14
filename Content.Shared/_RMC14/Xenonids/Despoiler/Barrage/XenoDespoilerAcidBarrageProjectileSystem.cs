using Content.Shared._RMC14.Explosion;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Despoiler.Lingering;
using Content.Shared.Projectiles;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Barrage;

public sealed class XenoDespoilerAcidBarrageProjectileSystem : EntitySystem
{
    [Dependency] private readonly SharedXenoHiveSystem _hive = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly RMCMapSystem _rmcMap = default!;

    private EntityQuery<XenoDespoilerLingeringAcidComponent> _lingeringQuery;

    public override void Initialize()
    {
        _lingeringQuery = GetEntityQuery<XenoDespoilerLingeringAcidComponent>();

        SubscribeLocalEvent<XenoDespoilerAcidBarrageProjectileComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnTerminating(Entity<XenoDespoilerAcidBarrageProjectileComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_net.IsClient)
            return;

        if (!TryComp(ent, out TransformComponent? xform))
            return;

        if (TerminatingOrDeleted(xform.ParentUid))
            return;

        if (_rmcMap.HasAnchoredEntityEnumerator<XenoDespoilerLingeringAcidComponent>(ent))
            return;

        var puddle = PredictedSpawnAtPosition(ent.Comp.LingeringAcidProto, xform.Coordinates);
        if (CompOrNull<ProjectileComponent>(ent)?.Shooter is not { } shooter)
            return;

        _hive.SetSameHive(shooter, puddle);

        if (!_lingeringQuery.TryComp(puddle, out var puddleComp))
            return;

        puddleComp.Caster = shooter;
        Dirty(puddle, puddleComp);
    }
}
