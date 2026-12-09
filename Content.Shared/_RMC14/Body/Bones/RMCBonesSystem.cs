using Content.Shared._RMC14.Body.Limbs;
using Content.Shared._RMC14.Body.Zones;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Stun;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._RMC14.Body.Bones;

public sealed class RMCBonesSystem : EntitySystem
{
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly SharedRMCEmoteSystem _emote = default!;
    [Dependency] private readonly RMCLimbHealthSystem _limbHealth = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SkillsSystem _skills = default!;

    private static readonly EntProtoId<SkillDefinitionComponent> EnduranceSkill = "RMCSkillEndurance";

    private readonly List<RMCTargetZone> _broken = new();

    private bool _bonesCanBreak;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCBonesComponent, RMCLimbDamagedEvent>(OnLimbDamaged);
        SubscribeLocalEvent<RMCBonesComponent, ExaminedEvent>(OnExamined);

        Subs.CVar(_config, RMCCVars.RMCBonesCanBreak, v => _bonesCanBreak = v, true);
    }

    private void OnLimbDamaged(Entity<RMCBonesComponent> ent, ref RMCLimbDamagedEvent args)
    {
        // TODO RMC14 brute that hurts an organ inside gets halved before it can break the bone
        var brute = args.IncomingBrute;
        if (brute <= FixedPoint2.Zero || !TryComp(ent, out RMCLimbHealthComponent? limbHealth))
            return;

        Entity<RMCLimbHealthComponent?> limbs = (ent.Owner, limbHealth);
        if (_bonesCanBreak && RollBreak(ent, limbs, args.Zone, brute, args.Brute))
            return;

        if (brute > ent.Comp.ScreamMinBrute &&
            _limbHealth.HasLimbFlags(limbs, args.Zone, RMCLimbFlags.Broken) &&
            _random.Prob(ent.Comp.ScreamChance))
        {
            Scream(ent);
        }
    }

    // only you can tell your own bone is broken
    private void OnExamined(Entity<RMCBonesComponent> ent, ref ExaminedEvent args)
    {
        if (args.Examiner != ent.Owner)
            return;

        _limbHealth.GetLimbsWithFlags(ent.Owner, RMCLimbFlags.Broken, _broken);
        if (_broken.Count == 0)
            return;

        using (args.PushGroup(nameof(RMCBonesSystem), -1))
        {
            foreach (var zone in _broken)
            {
                var limb = Loc.GetString($"rmc-target-zone-{zone}");
                args.PushMarkup(Loc.GetString("rmc-bones-examine-broken", ("limb", limb)));
            }
        }
    }

    // a limb needs enough brute on it from before the hit to break, and the more of the hit that gets past the internal armour the likelier it is
    private bool RollBreak(
        Entity<RMCBonesComponent> ent,
        Entity<RMCLimbHealthComponent?> limbs,
        RMCTargetZone zone,
        FixedPoint2 brute,
        FixedPoint2 landed)
    {
        if (!_limbHealth.TryGetDefinition(limbs, zone, out var definition))
            return false;

        // TODO RMC14 a hit that would break a bone thats already broken stops it knitting back together
        var limb = _limbHealth.GetLimb(limbs, zone);
        if (limb.Flags.HasFlag(RMCLimbFlags.Broken))
            return false;

        // the hit is already on the ledger so take it back off for the brute from before it
        var bruteBefore = limb.Brute - landed;
        if (bruteBefore <= definition.BreakThreshold)
            return false;

        var damage = _limbHealth.ReduceInternalDamage(limbs, zone, brute.Double() * ent.Comp.BreakDamageMultiplier, bruteBefore);
        var chance = Math.Min(1, damage * ent.Comp.BreakChancePerDamage);
        return _random.Prob((float) chance) && TryBreakBone(ent.AsNullable(), zone);
    }

    private void Scream(Entity<RMCBonesComponent> ent)
    {
        if (HasComp<RMCUnconsciousComponent>(ent))
            return;

        _emote.TryEmoteWithChat(ent, ent.Comp.ScreamEmote, cooldown: ent.Comp.ScreamCooldown);
    }

    /// <summary>
    ///     the mobs endurance decides it unless a chance is given and the bone break chance event can still change it,
    ///     gives false when the mob has no bones that break, the limb is missing or already broken or it withstood the blow,
    /// </summary>
    /// <param name="chance">from 0 to 1, null rolls against endurance</param>
    public bool TryBreakBone(Entity<RMCBonesComponent?> ent, RMCTargetZone zone, float? chance = null)
    {
        if (_net.IsClient || !Resolve(ent, ref ent.Comp, false))
            return false;

        zone = zone.ToDamageZone();
        if (!_limbHealth.TryGetDefinition(ent.Owner, zone, out _) ||
            _limbHealth.IsMissing(ent.Owner, zone) ||
            _limbHealth.HasLimbFlags(ent.Owner, zone, RMCLimbFlags.Broken))
        {
            return false;
        }

        // anyone at endurance 2 or less always breaks and every level past that cuts the chance more
        chance ??= 1f / Math.Clamp(_skills.GetSkill(ent.Owner, EnduranceSkill) - 1, 1, 100);
        var ev = new RMCBoneBreakChanceEvent(zone, chance.Value);
        RaiseLocalEvent(ent, ref ev);

        var limb = Loc.GetString($"rmc-target-zone-{zone}");
        var target = Identity.Entity(ent, EntityManager);
        if (!_random.Prob(Math.Clamp(ev.Chance, 0f, 1f)))
        {
            _popup.PopupEntity(Loc.GetString("rmc-bones-withstand-self", ("limb", limb)), ent, ent, PopupType.MediumCaution);
            _popup.PopupEntity(Loc.GetString("rmc-bones-withstand-others", ("target", target)), ent, Filter.PvsExcept(ent), true, PopupType.SmallCaution);
            return false;
        }

        if (!_limbHealth.AddLimbFlags(ent.Owner, zone, RMCLimbFlags.Broken))
            return false;

        // TODO RMC14 pain from the break and the limb counting as hurt until its fixed
        _popup.PopupEntity(Loc.GetString("rmc-bones-break-self", ("limb", limb)), ent, ent, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("rmc-bones-break-others", ("target", target)), ent, Filter.PvsExcept(ent), true, PopupType.MediumCaution);
        _audio.PlayPvs(ent.Comp.BreakSound, ent);
        Scream((ent.Owner, ent.Comp));
        return true;
    }
}
