using System.Diagnostics.CodeAnalysis;
using Content.Shared.Body.Organ;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Content.Shared.StatusEffect;
using Content.Shared.Traits.Assorted;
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

            // poor vision leaves its damage on the body instead of the eyes so upstream has to heal that part
            return body.Comp.EyeDamage <= body.Comp.MinDamage;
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

    // hurt eyes get mended like any other organ so this is only for the ones that never saw right
    private bool TryGetBadEyes(
        EntityUid body,
        [NotNullWhen(true)] out Entity<RMCEyesComponent, RMCOrganComponent>? eyes)
    {
        eyes = null;
        return HasComp<PermanentBlindnessComponent>(body) && TryGetOrgan(body, out eyes);
    }

    /// <summary>
    ///     null when the mob has no eyes or no poor vision to fix
    /// </summary>
    public RMCEyeSurgeryStep? GetEyeSurgeryStep(EntityUid body)
    {
        return TryGetBadEyes(body, out var eyes) ? eyes.Value.Comp1.SurgeryStep : null;
    }

    public bool TryDoEyeSurgeryStep(EntityUid body)
    {
        if (!TryGetBadEyes(body, out var eyes))
            return false;

        var (eyesId, eyesComp, organ) = eyes.Value;
        if (eyesComp.SurgeryStep < RMCEyeSurgeryStep.Cauterize)
        {
            eyesComp.SurgeryStep++;
            Dirty(eyesId, eyesComp);
            return true;
        }

        eyesComp.SurgeryStep = RMCEyeSurgeryStep.Cut;
        Dirty(eyesId, eyesComp);
        HealOrgan((eyesId, organ), organ.Damage);

        // removing it leaves its damage behind
        RemComp<PermanentBlindnessComponent>(body);
        if (TryComp(body, out BlindableComponent? blindable))
            _blindable.AdjustEyeDamage((body, blindable), -blindable.EyeDamage);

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
