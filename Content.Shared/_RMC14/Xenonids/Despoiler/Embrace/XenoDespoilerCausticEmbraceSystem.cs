using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Random;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared._RMC14.Xenonids.Despoiler.Catalyze;
using Content.Shared._RMC14.Xenonids.Effects;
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
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using System.Numerics;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Embrace;

public sealed partial class XenoDespoilerCausticEmbraceSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private XenoDespoilerCatalyzeSystem _despoilerCatalyze = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedRMCEmoteSystem _rmcEmote = default!;
    [Dependency] private RMCPseudoRandomSystem _rmcPseudoRandom = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private XenoEffectSystem _xenoEffect = default!;
    [Dependency] private XenoLeapSystem _xenoLeap = default!;
    [Dependency] private XenoSpitSystem _xenoSpit = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedMeleeWeaponSystem _weapons = default!;
    [Dependency] private SharedRMCMeleeWeaponSystem _rmcweapons = default!;
    public const float SplashRange = 1.5f;

    private EntityQuery<UserAcidedComponent> _userAcidedQuery;

    private readonly HashSet<Entity<MobStateComponent>> _hit = new();

    public override void Initialize()
    {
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

        //Act like a normal damage thing
        var baseDamage = _weapons.GetDamage(ent, ent);

        if (baseDamage == null)
            return;

        var hitEvent = new MeleeHitEvent(new List<EntityUid> { target }, ent, ent, baseDamage, null);
        RaiseLocalEvent(ent, hitEvent);

        if (!hitEvent.Handled)
        {
            var attackedEvent = new AttackedEvent(ent, ent, target.ToCoordinates());
            RaiseLocalEvent(target, attackedEvent);

            var modifiedDamage = DamageSpecifier.ApplyModifierSets(baseDamage + hitEvent.BonusDamage + attackedEvent.BonusDamage, hitEvent.ModifiersList);

            var damage = _damageable.TryChangeDamage(target, modifiedDamage, origin: ent, tool: ent);

            if (damage?.GetTotal() > FixedPoint2.Zero)
            {
                var filter = Filter.Pvs(target, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == ent.Owner);
                _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { ent }, filter);
            }

            _rmcweapons.DoLunge(ent, target);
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
        _lookup.GetEntitiesInRange(xeno.Owner.ToCoordinates(), SplashRange, _hit);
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

        if (hit)
            _audio.PlayPredicted(xeno.Comp.AcidDamageSound, xeno, xeno);

        var xoroshiro = _rmcPseudoRandom.GetXoroshiro64S(xeno);
        var telegraphs = new List<XenoEffect>(8);
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                var tile = center.Offset(new Vector2(dx, dy));
                telegraphs.Add(new XenoEffect(xeno.Comp.TelegraphProto, GetNetCoordinates(tile)));

                if (!_rmcPseudoRandom.Prob(ref xoroshiro, xeno.Comp.LingeringAcidChance))
                    continue;

                var puddle = PredictedSpawnAtPosition(xeno.Comp.LingeringAcidProto, tile);
                _hive.SetSameHive(xeno.Owner, puddle);
            }
        }

        // server can stop the leap without the client predicting it
        _xenoEffect.SpawnConfirmedEffects(xeno, telegraphs);
    }

    public bool IsValidVictim(EntityUid victim, EntityUid caster)
    {
        return victim != caster &&
               HasComp<MobStateComponent>(victim) &&
               !_hive.FromSameHiveOrAlly(caster, victim);
    }
}
