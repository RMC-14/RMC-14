using Content.Shared.Body.Organ;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Content.Shared.StatusEffect;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Body.Organs;

// everything that only hurts the eyes and what hurt eyes do
// TODO RMC14 a mob with its eyes taken out is blind until they go back in and the fog goes with them
// TODO RMC14 a screwdriver aimed at the eyes does 8 to 20 damage to them if theres no eye protection
public sealed partial class RMCOrganSystem
{
    private static readonly ProtoId<StatusEffectPrototype> BlindKey = TemporaryBlindnessSystem.BlindingStatusEffect;

    private void OnGetBlur(Entity<BlindableComponent> ent, ref GetBlurEvent args)
    {
        if (IsInOrganStasis(ent.Owner) || !TryGetOrgan<RMCEyesComponent>(ent.Owner, out var eyes))
            return;

        var organ = eyes.Value.Comp2;
        if (organ.Status < RMCOrganStatus.Bruised)
            return;

        // turned into upstream eye damage so the fog thickens the same way
        args.Blur += (organ.Damage * ent.Comp.MaxDamage / organ.BrokenDamage).Float();
    }

    /// <summary>
    ///     lets the eye organ take upstream eye damage and healing,
    ///     returns false when upstream has to deal with it because there are no eyes to hurt
    /// </summary>
    public bool TryAdjustEyeDamage(Entity<BlindableComponent> body, int amount)
    {
        if (!_organsCanBeDamaged || !TryGetOrgan<RMCEyesComponent>(body.Owner, out var eyes))
            return false;

        var (eyesId, _, organ) = eyes.Value;
        var damage = organ.BrokenDamage * amount / body.Comp.MaxDamage;
        if (damage < FixedPoint2.Zero)
        {
            HealOrgan((eyesId, organ), -damage);
            return true;
        }

        // upstream damage stops at blind so this stops at broken
        TryDamageOrgan((eyesId, organ), FixedPoint2.Min(damage, organ.BrokenDamage - organ.Damage));
        return true;
    }

    public bool TryWeldGlare(EntityUid user, EntityUid tool)
    {
        if (!_organsCanBeDamaged || !TryGetOrgan<RMCEyesComponent>(user, out var eyes))
            return false;

        if (_net.IsClient)
            return true;

        var ev = new GetEyeProtectionEvent();
        RaiseLocalEvent(user, ev);

        var (eyesId, eyesComp, organ) = eyes.Value;
        foreach (var glare in eyesComp.WeldGlares)
        {
            if (ev.Protection >= glare.Under)
                continue;

            var old = organ.Damage;
            TryDamageOrgan((eyesId, organ), glare.Damage.Next(_random));
            if (organ.Damage > glare.ExtraOver)
                TryDamageOrgan((eyesId, organ), glare.ExtraDamage.Next(_random));

            var popup = GetGlarePopup(eyesComp, organ, glare, old);
            _popup.PopupEntity(Loc.GetString(popup, ("tool", tool)), user, user, PopupType.MediumCaution);
            break;
        }

        return true;
    }

    private static LocId GetGlarePopup(
        RMCEyesComponent eyes,
        RMCOrganComponent organ,
        RMCWeldGlare glare,
        FixedPoint2 old)
    {
        // getting worse is bigger news than the glare
        if (old < organ.BrokenDamage && organ.Damage >= organ.BrokenDamage)
            return eyes.BrokenPopup;

        if (old < organ.BruisedDamage && organ.Damage >= organ.BruisedDamage)
            return eyes.BruisedPopup;

        if (old <= eyes.SoreDamage && organ.Damage > eyes.SoreDamage)
            return eyes.SorePopup;

        return glare.Popup;
    }

    private void UpdateFog(EntityUid organ)
    {
        if (_eyesQuery.HasComp(organ) && TryComp(organ, out OrganComponent? inBody) && inBody.Body is { } body)
            _blurryVision.UpdateBlurMagnitude(body);
    }

    private void EyesActUp(EntityUid body, RMCOrganComponent organ, RMCEyesComponent eyes)
    {
        // the longest one wins so this never cuts short another source
        if (organ.Status >= RMCOrganStatus.Broken)
            _status.TryAddStatusEffect<TemporaryBlindnessComponent>(body, BlindKey, eyes.BlindTime, true);
    }
}
