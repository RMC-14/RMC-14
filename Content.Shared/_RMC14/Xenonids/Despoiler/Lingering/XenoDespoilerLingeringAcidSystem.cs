using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Physics.Events;
using Robust.Shared.Random;
using Robust.Shared.Spawners;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Lingering;

public sealed class XenoDespoilerLingeringAcidSystem : EntitySystem
{
    [Dependency] private readonly SharedXenoHiveSystem _hive = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;

    private EntityQuery<MobStateComponent> _mobStateQuery;

    public override void Initialize()
    {
        _mobStateQuery = GetEntityQuery<MobStateComponent>();

        SubscribeLocalEvent<XenoDespoilerLingeringAcidComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<XenoDespoilerLingeringAcidComponent, StartCollideEvent>(OnCollide);
    }

    private void OnMapInit(Entity<XenoDespoilerLingeringAcidComponent> ent, ref MapInitEvent args)
    {
        var min = (float)ent.Comp.MinLifetime.TotalSeconds;
        var max = (float)ent.Comp.MaxLifetime.TotalSeconds;
        var despawn = EnsureComp<TimedDespawnComponent>(ent);
        despawn.Lifetime = _random.NextFloat(min, max);
    }

    private void OnCollide(Entity<XenoDespoilerLingeringAcidComponent> ent, ref StartCollideEvent args)
    {
        if (!args.OtherFixture.Hard)
            return;

        var target = args.OtherEntity;
        if (!_mobStateQuery.TryComp(target, out var mobState) || _mobState.IsDead(target, mobState))
            return;

        if (_hive.FromSameHiveOrAlly(ent.Owner, target))
            return;

        var dmg = new DamageSpecifier(ent.Comp.CrossBurnDamage);
        _damageable.TryChangeDamage(target, dmg, ignoreResistances: false, origin: ent.Comp.Caster);
    }
}
