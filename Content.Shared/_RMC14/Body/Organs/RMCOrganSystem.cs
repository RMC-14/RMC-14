using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Body.Limbs;
using Content.Shared._RMC14.Body.Zones;
using Content.Shared._RMC14.CCVar;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Rejuvenate;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Body.Organs;

// TODO RMC14 admin commands to hurt and heal organs
// TODO RMC14 emps hurt robotic organs
// TODO RMC14 the health analyzer lists hurt organs
// TODO RMC14 surgery to mend hurt organs and to take them out and put them back in
public sealed partial class RMCOrganSystem : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly List<Entity<RMCOrganComponent>> _limbOrgans = new();

    private EntityQuery<RMCOrganComponent> _organQuery;
    private bool _organsCanBeDamaged;

    public override void Initialize()
    {
        _organQuery = GetEntityQuery<RMCOrganComponent>();

        SubscribeLocalEvent<BodyComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<BodyComponent, RMCLimbDamagedEvent>(OnLimbDamaged);

        Subs.CVar(_config, RMCCVars.RMCOrgansCanBeDamaged, v => _organsCanBeDamaged = v, true);
    }

    private void OnRejuvenate(Entity<BodyComponent> ent, ref RejuvenateEvent args)
    {
        foreach (var (id, _) in _body.GetBodyOrgans(ent, ent.Comp))
        {
            if (_organQuery.TryComp(id, out var organ))
                SetDamage((id, organ), FixedPoint2.Zero);
        }
    }

    // the brute a hit sent to an organ lands on one picked at random from inside the limb it hit
    private void OnLimbDamaged(Entity<BodyComponent> ent, ref RMCLimbDamagedEvent args)
    {
        if (args.OrganBrute <= FixedPoint2.Zero || !TryPickOrgan(ent, args.Zone, out var organ))
            return;

        TryDamageOrgan(organ.Value.AsNullable(), args.OrganBrute);
    }

    // a random organ that can be hurt inside the body part for this limb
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

    /// <summary>
    ///     hurts the organ by this much less whatever it shrugs off,
    ///     gives false when organs cant be hurt or nothing changed
    /// </summary>
    public bool TryDamageOrgan(Entity<RMCOrganComponent?> organ, FixedPoint2 amount)
    {
        if (!_organsCanBeDamaged || amount <= FixedPoint2.Zero || !Resolve(organ, ref organ.Comp, false))
            return false;

        // TODO RMC14 a popup that something inside the limb hurts a lot and hurt organs doubling status pain, both wait on pain
        return SetDamage((organ, organ.Comp), organ.Comp.Damage + amount * organ.Comp.DamageMultiplier);
    }

    /// <summary>
    ///     heals the organ by this much down to no damage at all,
    ///     gives false when there was nothing to heal
    /// </summary>
    public bool HealOrgan(Entity<RMCOrganComponent?> organ, FixedPoint2 amount)
    {
        if (amount <= FixedPoint2.Zero || !Resolve(organ, ref organ.Comp, false))
            return false;

        return SetDamage((organ, organ.Comp), FixedPoint2.Max(organ.Comp.Damage - amount, FixedPoint2.Zero));
    }

    /// <summary>
    ///     the first organ in the body with this component, like the heart
    /// </summary>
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

    /// <summary>
    ///     fills the list with every organ in the body that can be hurt
    /// </summary>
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

    /// <summary>
    ///     keeps the mobs hurt organs from acting up for this long,
    ///     whatever keeps it going calls this again every tick
    /// </summary>
    public void ApplyOrganStasis(EntityUid body, TimeSpan duration)
    {
        var stasis = EnsureComp<RMCOrganStasisComponent>(body);
        var endsAt = _timing.CurTime + duration;
        if (stasis.EndsAt >= endsAt)
            return;

        stasis.EndsAt = endsAt;
        Dirty(body, stasis);
    }

    /// <summary>
    ///     whether the mobs hurt organs are being kept from acting up
    /// </summary>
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

        if (old != organ.Comp.Status && TryComp(organ, out OrganComponent? inBody) && inBody.Body is { } body)
        {
            var ev = new RMCOrganStatusChangedEvent(organ, old, organ.Comp.Status);
            RaiseLocalEvent(body, ref ev);
        }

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

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        // stasis that stopped getting topped up runs out
        var time = _timing.CurTime;
        var stasis = EntityQueryEnumerator<RMCOrganStasisComponent>();
        while (stasis.MoveNext(out var uid, out var comp))
        {
            if (comp.EndsAt <= time)
                RemCompDeferred<RMCOrganStasisComponent>(uid);
        }
    }
}
