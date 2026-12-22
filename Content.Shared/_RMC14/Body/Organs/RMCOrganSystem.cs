using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Body.Limbs;
using Content.Shared._RMC14.Body.Zones;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Medical.Stasis;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Jittering;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Body.Organs;

// TODO RMC14 emps hurt robotic organs
// TODO RMC14 the body scanner lists hurt organs and the health analyzer doesnt say to defib a broken heart
// TODO RMC14 surgery to mend hurt organs and to take them out and put them back in
public sealed partial class RMCOrganSystem : EntitySystem
{
    [Dependency] private BlindableSystem _blindable = default!;
    [Dependency] private SharedBloodstreamSystem _bloodstream = default!;
    [Dependency] private BlurryVisionSystem _blurryVision = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedRMCEmoteSystem _emote = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedRMCBloodstreamSystem _rmcBloodstream = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly List<Entity<RMCOrganComponent>> _limbOrgans = new();
    private readonly List<Entity<RMCOrganComponent>> _bodyOrgans = new();
    private readonly List<EntityUid> _breathCaught = new();

    private EntityQuery<RMCBrainComponent> _brainQuery;
    private EntityQuery<RMCEyesComponent> _eyesQuery;
    private EntityQuery<RMCLungsComponent> _lungsQuery;
    private EntityQuery<RMCOrganComponent> _organQuery;
    private EntityQuery<RMCPoisoningOrganComponent> _poisoningQuery;
    private bool _organsCanBeDamaged;

    public override void Initialize()
    {
        _brainQuery = GetEntityQuery<RMCBrainComponent>();
        _eyesQuery = GetEntityQuery<RMCEyesComponent>();
        _lungsQuery = GetEntityQuery<RMCLungsComponent>();
        _organQuery = GetEntityQuery<RMCOrganComponent>();
        _poisoningQuery = GetEntityQuery<RMCPoisoningOrganComponent>();

        SubscribeLocalEvent<BlindableComponent, GetBlurEvent>(OnGetBlur);
        SubscribeLocalEvent<BodyComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<BodyComponent, RMCLimbDamagedEvent>(OnLimbDamaged);
        SubscribeLocalEvent<RMCLiverToxinsComponent, DamageChangedEvent>(OnLiverToxinsDamageChanged);
        SubscribeLocalEvent<RMCLostBreathComponent, DamageStateNonDeadAttemptEvent>(OnLostBreathNonDeadAttempt);

        Subs.CVar(_config, RMCCVars.RMCOrgansCanBeDamaged, v => _organsCanBeDamaged = v, true);
    }

    private void OnRejuvenate(Entity<BodyComponent> ent, ref RejuvenateEvent args)
    {
        RemComp<RMCLostBreathComponent>(ent);
        foreach (var (id, _) in _body.GetBodyOrgans(ent, ent.Comp))
        {
            if (_organQuery.TryComp(id, out var organ))
                SetDamage((id, organ), FixedPoint2.Zero);
        }
    }

    private void OnLimbDamaged(Entity<BodyComponent> ent, ref RMCLimbDamagedEvent args)
    {
        if (args.OrganBrute > FixedPoint2.Zero)
            TryDamageRandomOrgan(ent.AsNullable(), args.Zone, args.OrganBrute);
    }

    private void OnLiverToxinsDamageChanged(Entity<RMCLiverToxinsComponent> ent, ref DamageChangedEvent args)
    {
        if (_net.IsClient)
            return;

        if (args.Damageable.DamagePerGroup.GetValueOrDefault(ent.Comp.ToxinGroup) < ent.Comp.Threshold)
        {
            RemComp<RMCPoisonedLiverComponent>(ent);
            return;
        }

        if (EnsureComp<RMCPoisonedLiverComponent>(ent, out var poisoned))
            return;

        // random so the first hit isnt always a full interval away
        poisoned.NextDamage = _timing.CurTime + _random.Next(ent.Comp.DamageEvery);
    }

    private bool TryPickOrgan(Entity<BodyComponent> body, RMCTargetZone zone, [NotNullWhen(true)] out Entity<RMCOrganComponent>? organ)
    {
        organ = null;
        _limbOrgans.Clear();
        foreach (var part in _body.GetBodyChildren(body, body.Comp))
        {
            if (part.Component.PartType.ToZone(part.Component.Symmetry) != zone)
                continue;

            foreach (var (id, _) in _body.GetPartOrgans(part.Id, part.Component))
            {
                if (_organQuery.TryComp(id, out var comp))
                    _limbOrgans.Add((id, comp));
            }
        }

        if (_limbOrgans.Count == 0)
            return false;

        organ = _random.Pick(_limbOrgans);
        return true;
    }

    public bool TryDamageOrgan(Entity<RMCOrganComponent?> organ, FixedPoint2 amount)
    {
        if (!_organsCanBeDamaged || amount <= FixedPoint2.Zero || !Resolve(organ, ref organ.Comp, false))
            return false;

        // TODO RMC14 a popup that something inside the limb hurts a lot and hurt organs doubling status pain, both wait on pain
        return SetDamage((organ, organ.Comp), organ.Comp.Damage + amount * organ.Comp.DamageMultiplier);
    }

    public bool TryDamageOrgan<T>(Entity<BodyComponent?> body, FixedPoint2 amount) where T : IComponent
    {
        return TryGetOrgan<T>(body, out var organ) && TryDamageOrgan((organ.Value.Owner, organ.Value.Comp2), amount);
    }

    public bool TryDamageRandomOrgan(Entity<BodyComponent?> body, RMCTargetZone zone, FixedPoint2 amount)
    {
        if (!Resolve(body, ref body.Comp, false) || !TryPickOrgan((body.Owner, body.Comp), zone, out var organ))
            return false;

        return TryDamageOrgan(organ.Value.AsNullable(), amount);
    }

    private bool TryGetOrganSlot(
        Entity<BodyComponent?> body,
        string slot,
        [NotNullWhen(true)] out BaseContainer? container)
    {
        container = null;
        if (!Resolve(body, ref body.Comp, false))
            return false;

        var containerId = SharedBodySystem.GetOrganContainerId(slot);
        foreach (var (id, _) in _body.GetBodyChildren(body, body.Comp))
        {
            if (_container.TryGetContainer(id, containerId, out container))
                return true;
        }

        return false;
    }

    // a body that never had the slot isnt missing the organ
    public bool IsOrganMissing(Entity<BodyComponent?> body, string slot)
    {
        return TryGetOrganSlot(body, slot, out var container) && container.Count == 0;
    }

    public void DeleteOrgan(Entity<BodyComponent?> body, string slot)
    {
        if (!TryGetOrganSlot(body, slot, out var container))
            return;

        foreach (var organ in container.ContainedEntities)
        {
            QueueDel(organ);
        }
    }

    public void RestoreMissingOrgans(Entity<BodyComponent?> body)
    {
        if (_net.IsClient ||
            !Resolve(body, ref body.Comp, false) ||
            !_prototype.TryIndex(body.Comp.Prototype, out var prototype))
        {
            return;
        }

        foreach (var part in prototype.Slots.Values)
        {
            foreach (var (slot, organ) in part.Organs)
            {
                if (TryGetOrganSlot(body, slot, out var container) && container.Count == 0)
                    SpawnInContainerOrDrop(organ, container.Owner, container.ID);
            }
        }
    }

    public bool HealOrgan(Entity<RMCOrganComponent?> organ, FixedPoint2 amount)
    {
        if (amount <= FixedPoint2.Zero || !Resolve(organ, ref organ.Comp, false))
            return false;

        return SetDamage((organ, organ.Comp), FixedPoint2.Max(organ.Comp.Damage - amount, FixedPoint2.Zero));
    }

    // skips the damage multiplier and the cvar so admins get exactly what they ask for
    public bool SetOrganDamage(Entity<RMCOrganComponent?> organ, FixedPoint2 damage)
    {
        if (!Resolve(organ, ref organ.Comp, false))
            return false;

        return SetDamage((organ, organ.Comp), FixedPoint2.Max(damage, FixedPoint2.Zero));
    }

    public bool TryGetOrgan<T>(Entity<BodyComponent?> body, [NotNullWhen(true)] out Entity<T, RMCOrganComponent>? organ)
        where T : IComponent
    {
        organ = null;
        if (!Resolve(body, ref body.Comp, false))
            return false;

        foreach (var (id, _) in _body.GetBodyOrgans(body, body.Comp))
        {
            if (!_organQuery.TryComp(id, out var rmcOrgan) || !TryComp(id, out T? comp))
                continue;

            organ = (id, comp, rmcOrgan);
            return true;
        }

        return false;
    }

    public void GetOrgans(Entity<BodyComponent?> body, List<Entity<RMCOrganComponent>> organs)
    {
        organs.Clear();
        if (!Resolve(body, ref body.Comp, false))
            return;

        foreach (var (id, _) in _body.GetBodyOrgans(body, body.Comp))
        {
            if (_organQuery.TryComp(id, out var organ))
                organs.Add((id, organ));
        }
    }

    // robotic organs need their own repairs
    public bool CanMend(Entity<RMCOrganComponent?> organ)
    {
        return Resolve(organ, ref organ.Comp, false) && !organ.Comp.Robotic && organ.Comp.Damage > FixedPoint2.Zero;
    }

    public void ApplyOrganStasis(EntityUid body, TimeSpan duration)
    {
        var stasis = EnsureComp<RMCOrganStasisComponent>(body);
        var endsAt = _timing.CurTime + duration;
        if (stasis.EndsAt >= endsAt)
            return;

        var starting = !IsInOrganStasis((body, stasis));
        stasis.EndsAt = endsAt;
        Dirty(body, stasis);
        if (starting)
            _blurryVision.UpdateBlurMagnitude(body);
    }

    public bool IsInOrganStasis(Entity<RMCOrganStasisComponent?> body)
    {
        return Resolve(body, ref body.Comp, false) && body.Comp.EndsAt > _timing.CurTime;
    }

    private bool SetDamage(Entity<RMCOrganComponent> organ, FixedPoint2 damage)
    {
        if (organ.Comp.Damage == damage)
            return false;

        var old = organ.Comp.Status;
        organ.Comp.Damage = damage;
        organ.Comp.Status = GetStatus(organ.Comp, damage);
        Dirty(organ);
        UpdateFog(organ);

        if (old != organ.Comp.Status)
            UpdateBruised(organ);

        return true;
    }

    private static RMCOrganStatus GetStatus(RMCOrganComponent organ, FixedPoint2 damage)
    {
        if (damage >= organ.BrokenDamage)
            return RMCOrganStatus.Broken;

        if (damage >= organ.BruisedDamage)
            return RMCOrganStatus.Bruised;

        if (damage >= organ.LittleBruisedDamage)
            return RMCOrganStatus.LittleBruised;

        return RMCOrganStatus.Healthy;
    }

    private void HurtLiverWithToxins(Entity<RMCLiverToxinsComponent> ent)
    {
        if (!TryGetOrgan<RMCLiverComponent>(ent.Owner, out var liver))
            return;

        var (liverId, _, liverOrgan) = liver.Value;
        if (liverOrgan.Damage < liverOrgan.BrokenDamage)
        {
            TryDamageOrgan((liverId, liverOrgan), ent.Comp.Damage);
            return;
        }

        GetOrgans(ent.Owner, _bodyOrgans);
        if (_bodyOrgans.Count > 0)
            TryDamageOrgan(_random.Pick(_bodyOrgans).AsNullable(), ent.Comp.Damage);
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        var stasis = EntityQueryEnumerator<RMCOrganStasisComponent>();
        while (stasis.MoveNext(out var uid, out var comp))
        {
            if (comp.EndsAt > time)
                continue;

            RemCompDeferred<RMCOrganStasisComponent>(uid);
            _blurryVision.UpdateBlurMagnitude(uid);
        }

        var poisoned = EntityQueryEnumerator<RMCPoisonedLiverComponent, RMCLiverToxinsComponent>();
        while (poisoned.MoveNext(out var uid, out var liver, out var toxins))
        {
            if (time < liver.NextDamage)
                continue;

            liver.NextDamage += toxins.DamageEvery;

            if (_mobState.IsDead(uid) || HasComp<CMInStasisComponent>(uid))
                continue;

            // TODO RMC14 the antitoxin also heals a liver thats only a little hurt every so often whatever the toxin damage
            if (_rmcBloodstream.TryGetChemicalSolution(uid, out _, out var chemicals) &&
                chemicals.ContainsPrototype(toxins.AntiToxin))
            {
                continue;
            }

            HurtLiverWithToxins((uid, toxins));
        }

        UpdateLostBreaths(time);
        UpdateBruisedOrgans(time);
    }
}
