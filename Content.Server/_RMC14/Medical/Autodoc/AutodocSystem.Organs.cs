using Content.Shared._RMC14.Body.Organs;
using Content.Shared._RMC14.Medical.Autodoc;
using Content.Shared._RMC14.Medical.Surgery.Steps.Parts;
using Content.Shared.Body.Part;

namespace Content.Server._RMC14.Medical.Autodoc;

// organ and eye surgery which go one step at a time so stopping one halfway leaves the patient half done
public sealed partial class AutodocSystem
{
    private readonly List<Entity<RMCOrganComponent>> _organs = new();

    private void StartOrganSurgery(Entity<AutodocComponent> autodoc, EntityUid occupant, TimeSpan time)
    {
        autodoc.Comp.CurrentSurgeryType = AutodocSurgeryType.OrganDamage;
        autodoc.Comp.SurgeryCompleteAt = time;
        autodoc.Comp.HurtOrgans.Clear();
        _organ.GetOrgans(occupant, _organs);
        foreach (var organ in _organs)
        {
            if (_organ.CanMend(organ.AsNullable()))
                autodoc.Comp.HurtOrgans.Add(organ);
        }

        if (TryStartOrganStep(autodoc, AutodocOrganStep.OpenIncision))
            _popup.PopupEntity(Loc.GetString("rmc-autodoc-organs-starting"), autodoc);
        else
            autodoc.Comp.SurgeryCompleteAt += autodoc.Comp.UnneededDelay;

        Dirty(autodoc);
    }

    // skips steps with nothing to do and goes on to the next organ once theres none left
    private bool TryStartOrganStep(Entity<AutodocComponent> autodoc, AutodocOrganStep step)
    {
        while (autodoc.Comp.HurtOrgans.Count > 0)
        {
            if (TryGetOrganPart(autodoc.Comp.HurtOrgans[0], out var organ, out var part))
            {
                for (; step <= AutodocOrganStep.CloseIncision; step++)
                {
                    if (GetOrganStepDuration(autodoc, organ, part, step) is not { } duration)
                        continue;

                    autodoc.Comp.OrganStep = step;
                    autodoc.Comp.SurgeryCompleteAt += duration;
                    return true;
                }
            }

            autodoc.Comp.HurtOrgans.RemoveAt(0);
            step = AutodocOrganStep.OpenIncision;
        }

        return false;
    }

    private bool TryGetOrganPart(
        EntityUid organId,
        out Entity<RMCOrganComponent> organ,
        out Entity<BodyPartComponent> part)
    {
        organ = default;
        part = default;
        if (!TryComp(organId, out RMCOrganComponent? organComp) ||
            !_container.TryGetContainingContainer((organId, null, null), out var container) ||
            !TryComp(container.Owner, out BodyPartComponent? partComp))
        {
            return false;
        }

        organ = (organId, organComp);
        part = (container.Owner, partComp);
        return true;
    }

    // null when theres nothing to do like on a limb thats already cut open
    private TimeSpan? GetOrganStepDuration(
        AutodocComponent autodoc,
        Entity<RMCOrganComponent> organ,
        Entity<BodyPartComponent> part,
        AutodocOrganStep step)
    {
        switch (step)
        {
            case AutodocOrganStep.OpenIncision:
                return HasComp<CMIncisionOpenComponent>(part) ? null : autodoc.IncisionManagerDuration;
            case AutodocOrganStep.OpenBones:
                // the abdomen has no bones in the way
                if (part.Comp.PartType == BodyPartType.Abdomen || HasComp<CMRibcageOpenComponent>(part))
                    return null;

                return autodoc.CircularSawDuration + autodoc.RetractorDuration;
            case AutodocOrganStep.FixOrgan:
                if (!HasComp<RMCBrainComponent>(organ))
                    return autodoc.FixOrganDuration;

                return organ.Comp.Damage > autodoc.BrainVeinDamage
                    ? autodoc.FixVeinDuration + autodoc.RemoveObjectDuration
                    : autodoc.RemoveObjectDuration;
            case AutodocOrganStep.CloseBones:
                return HasComp<CMRibcageOpenComponent>(part)
                    ? autodoc.RetractorDuration + autodoc.BoneGelDuration
                    : null;
            case AutodocOrganStep.CloseIncision:
                return HasComp<CMIncisionOpenComponent>(part) ? autodoc.CauteryDuration : null;
            default:
                return null;
        }
    }

    private void PerformOrganStep(Entity<AutodocComponent> autodoc)
    {
        if (autodoc.Comp.HurtOrgans.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("rmc-autodoc-unneeded"), autodoc);
        }
        else
        {
            if (TryGetOrganPart(autodoc.Comp.HurtOrgans[0], out var organ, out var part))
                DoOrganStep(autodoc, organ, part);

            if (TryStartOrganStep(autodoc, autodoc.Comp.OrganStep + 1))
            {
                Dirty(autodoc);
                return;
            }
        }

        autodoc.Comp.OrganDamage = false;
        autodoc.Comp.CurrentSurgeryType = AutodocSurgeryType.None;
        Dirty(autodoc);
    }

    private void DoOrganStep(
        Entity<AutodocComponent> autodoc,
        Entity<RMCOrganComponent> organ,
        EntityUid part)
    {
        switch (autodoc.Comp.OrganStep)
        {
            case AutodocOrganStep.OpenIncision:
                // TODO RMC14 the cut does 1 damage once small wounds heal by themselves and it cant break the bone
                EnsureComp<CMIncisionOpenComponent>(part);
                EnsureComp<CMBleedersClampedComponent>(part);
                EnsureComp<CMSkinRetractedComponent>(part);
                break;
            case AutodocOrganStep.OpenBones:
                EnsureComp<CMRibcageSawedComponent>(part);
                EnsureComp<CMRibcageOpenComponent>(part);
                break;
            case AutodocOrganStep.FixOrgan:
                _organ.HealOrgan(organ.AsNullable(), organ.Comp.Damage);
                _audio.PlayPvs(autodoc.Comp.SurgeryStepSound, autodoc);
                break;
            case AutodocOrganStep.CloseBones:
                CloseBones(part);
                break;
            case AutodocOrganStep.CloseIncision:
                CloseIncision(part);
                break;
        }
    }

    private void CloseBones(EntityUid part)
    {
        RemComp<CMRibcageOpenComponent>(part);
        RemComp<CMRibcageSawedComponent>(part);
    }

    private void CloseIncision(EntityUid part)
    {
        RemComp<CMSkinRetractedComponent>(part);
        RemComp<CMBleedersClampedComponent>(part);
        RemComp<CMIncisionOpenComponent>(part);
    }

    private void StartEyeSurgery(Entity<AutodocComponent> autodoc, EntityUid occupant, TimeSpan time)
    {
        autodoc.Comp.CurrentSurgeryType = AutodocSurgeryType.EyeSurgery;
        if (_organ.GetEyeSurgeryStep(occupant) is { } step)
        {
            autodoc.Comp.SurgeryCompleteAt = time + GetEyeStepDuration(autodoc, step);
            _popup.PopupEntity(Loc.GetString("rmc-autodoc-eyes-starting"), autodoc);
        }
        else
        {
            autodoc.Comp.SurgeryCompleteAt = time + autodoc.Comp.UnneededDelay;
        }

        Dirty(autodoc);
    }

    private static TimeSpan GetEyeStepDuration(AutodocComponent autodoc, RMCEyeSurgeryStep step)
    {
        return step switch
        {
            RMCEyeSurgeryStep.Cut => autodoc.ScalpelDuration,
            RMCEyeSurgeryStep.ClampBleeders => autodoc.HemostatDuration,
            RMCEyeSurgeryStep.Retract => autodoc.RetractorDuration,
            RMCEyeSurgeryStep.FixVeins => autodoc.FixVeinDuration,
            _ => autodoc.CauteryDuration,
        };
    }

    private void PerformEyeStep(Entity<AutodocComponent> autodoc, EntityUid occupant)
    {
        if (!_organ.TryDoEyeSurgeryStep(occupant))
        {
            _popup.PopupEntity(Loc.GetString("rmc-autodoc-unneeded"), autodoc);
        }
        else if (_organ.GetEyeSurgeryStep(occupant) is { } next)
        {
            autodoc.Comp.SurgeryCompleteAt += GetEyeStepDuration(autodoc, next);
            Dirty(autodoc);
            return;
        }
        else
        {
            _audio.PlayPvs(autodoc.Comp.SurgeryStepSound, autodoc);
        }

        autodoc.Comp.EyeSurgery = false;
        autodoc.Comp.CurrentSurgeryType = AutodocSurgeryType.None;
        Dirty(autodoc);
    }
}
