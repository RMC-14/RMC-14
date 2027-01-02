using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Synth;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Robust.Shared.Network;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Smoke;

public sealed partial class RMCBadSmokeSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedRMCEmoteSystem _rmcEmote = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<RMCBadSmokeComponent>();
        while (query.MoveNext(out var uid, out var smoke))
        {
            if (time < smoke.NextTick)
                continue;

            smoke.NextTick = time + smoke.Every;
            _mobs.Clear();
            _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(uid), smoke.Range, _mobs);
            foreach (var mob in _mobs)
            {
                Affect((uid, smoke), mob);
            }
        }
    }

    private void Affect(Entity<RMCBadSmokeComponent> smoke, EntityUid mob)
    {
        if (_internals.AreInternalsWorking(mob) || HasComp<SynthComponent>(mob))
            return;

        if (_random.Prob(smoke.Comp.DropChance))
            _hands.TryDrop(mob, checkActionBlocker: false);

        _damageable.TryChangeDamage(mob, smoke.Comp.Damage, origin: smoke);

        if (HasComp<HumanoidAppearanceComponent>(mob))
            _rmcEmote.TryEmoteWithChat(mob, smoke.Comp.Emote, cooldown: smoke.Comp.EmoteCooldown);
    }
}
