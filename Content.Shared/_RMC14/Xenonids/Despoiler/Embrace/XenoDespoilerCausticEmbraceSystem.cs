using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Random;
using Content.Shared._RMC14.Xenonids.Despoiler.Catalyze;
using Content.Shared._RMC14.Xenonids.Despoiler.Lingering;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Projectile.Spit;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Effects;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using System.Numerics;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Embrace;

public sealed class XenoDespoilerCausticEmbraceSystem : EntitySystem
{
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly XenoDespoilerCatalyzeSystem _despoilerCatalyze = default!;
    [Dependency] private readonly SharedXenoHiveSystem _hive = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedRMCEmoteSystem _rmcEmote = default!;
    [Dependency] private readonly RMCPseudoRandomSystem _rmcPseudoRandom = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly XenoLeapSystem _xenoLeap = default!;
    [Dependency] private readonly XenoSpitSystem _xenoSpit = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;
    [Dependency] private readonly SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly INetManager _net = default!;

    private EntityQuery<XenoDespoilerLingeringAcidComponent> _lingeringQuery;
    private EntityQuery<UserAcidedComponent> _userAcidedQuery;

    private readonly HashSet<Entity<MobStateComponent>> _hit = new();

    public override void Initialize()
    {
        _lingeringQuery = GetEntityQuery<XenoDespoilerLingeringAcidComponent>();
        _userAcidedQuery = GetEntityQuery<UserAcidedComponent>();

        SubscribeLocalEvent<XenoDespoilerCausticEmbraceComponent, XenoLeapStoppedEvent>(OnLeapStopped);
        SubscribeLocalEvent<XenoDespoilerCausticEmbraceComponent, XenoLeapHitEvent>(OnLeapHit);
        SubscribeLocalEvent<XenoDespoilerCausticEmbraceComponent, XenoDespoilerEmpoweredEvent>(OnEmpowered);
        SubscribeLocalEvent<XenoDespoilerCausticEmbraceComponent, XenoDespoilerUnempoweredEvent>(OnUnempowered);
    }

    private void OnLeapStopped(Entity<XenoDespoilerCausticEmbraceComponent> ent, ref XenoLeapStoppedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        _rmcEmote.TryEmoteWithChat(ent, ent.Comp.Emote);
        if (!_despoilerCatalyze.TakeEmpowerment(ent.Owner))
        {
            DamageAndSplash(ent);
            return;
        }
    }

    private void OnLeapHit(Entity<XenoDespoilerCausticEmbraceComponent> ent, ref XenoLeapHitEvent args)
    {
        var target = args.Hit;
        if (_hive.FromSameHiveOrAlly(ent.Owner, target))
            return;

        if (!_despoilerCatalyze.IsEmpowered(ent.Owner))
            return;

        _audio.PlayPredicted(ent.Comp.EmpoweredDamageSound, ent, ent);

        var damage = _damageable.TryChangeDamage(target, ent.Comp.EmpoweredDamage, origin: ent, tool: ent);

        if (damage?.GetTotal() > FixedPoint2.Zero)
        {
            var filter = Filter.Pvs(target, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == ent.Owner);
            _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { ent }, filter);
        }

        if (!_userAcidedQuery.HasComp(target))
            _xenoSpit.ApplyOrExtendAcid(target, ent.Comp.Acid);

        _xenoSpit.EnhanceAcid(target, 2);
        _xenoSpit.EnhanceAcid(target, 3);

        _stun.TryParalyze(target, ent.Comp.EmpoweredParalyzeDuration, true);

        if (_net.IsServer)
            SpawnAttachedTo(ent.Comp.Effect, target.ToCoordinates());
    }

    private void OnEmpowered(Entity<XenoDespoilerCausticEmbraceComponent> ent, ref XenoDespoilerEmpoweredEvent args)
    {
        _xenoLeap.SetRange(ent.Owner, ent.Comp.EmpoweredRange);
    }

    private void OnUnempowered(Entity<XenoDespoilerCausticEmbraceComponent> ent, ref XenoDespoilerUnempoweredEvent args)
    {
        _xenoLeap.SetRange(ent.Owner, ent.Comp.NormalRange);
    }

    private void DamageAndSplash(Entity<XenoDespoilerCausticEmbraceComponent> xeno)
    {
        var center = _xform.GetMoverCoordinates(xeno.Owner);

        _hit.Clear();
        _lookup.GetEntitiesInRange(xeno.Owner.ToCoordinates(), 1.5f, _hit);
        bool hit = false;
        foreach (var ent in _hit)
        {
            if (!IsValidVictim(ent, xeno))
                continue;

            hit = true;

            var damage = _damageable.TryChangeDamage(ent, xeno.Comp.SplashDamage, origin: xeno, tool: xeno);

            if (damage?.GetTotal() > FixedPoint2.Zero)
            {
                var filter = Filter.Pvs(ent, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == xeno.Owner);
                _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { ent }, filter);
            }
        }

        if (hit && _net.IsServer)
            _audio.PlayEntity(xeno.Comp.AcidDamageSound, xeno, xeno);

        var xoroshiro = _rmcPseudoRandom.GetXoroshiro64S(xeno);
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                var tile = center.Offset(new Vector2(dx, dy));
                var telegraph = PredictedSpawnAtPosition(xeno.Comp.TelegraphProto, tile);
                _hive.SetSameHive(xeno.Owner, telegraph);

                // TODO RMC14 make stopleap stop mispredicting so bad
                if (_net.IsClient)
                    continue;

                if (!_rmcPseudoRandom.Prob(ref xoroshiro, xeno.Comp.LingeringAcidChance))
                    continue;

                var puddle = PredictedSpawnAtPosition(xeno.Comp.LingeringAcidProto, tile);
                _hive.SetSameHive(xeno.Owner, puddle);

                if (!_lingeringQuery.TryComp(puddle, out var puddleComp))
                    continue;

                puddleComp.Caster = xeno;
                Dirty(puddle, puddleComp);
            }
        }
    }

    private bool IsValidVictim(EntityUid victim, EntityUid caster)
    {
        return victim != caster &&
               HasComp<MobStateComponent>(victim) &&
               !_hive.FromSameHiveOrAlly(caster, victim);
    }
}
